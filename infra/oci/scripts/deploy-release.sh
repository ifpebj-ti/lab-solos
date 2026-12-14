#!/usr/bin/env bash
set -Eeuo pipefail

deploy_dir="${LABON_DEPLOY_DIR:-/opt/labon}"
compose_file="${LABON_COMPOSE_FILE:-${deploy_dir}/docker-compose-prod.yml}"
env_file="${LABON_ENV_FILE:-${deploy_dir}/.env}"
observability_compose_file="${LABON_OBSERVABILITY_COMPOSE_FILE:-${deploy_dir}/infra/observability/compose.yml}"
observability_env_file="${LABON_OBSERVABILITY_ENV_FILE:-${deploy_dir}/infra/observability/.env}"
state_file="${LABON_STATE_FILE:-${deploy_dir}/.deployed-version}"
lock_file="${LABON_LOCK_FILE:-${deploy_dir}/.deploy.lock}"
target_version="${1:-}"

log() {
  printf '[labon-deploy] %s\n' "$*"
}

fail() {
  log "ERRO: $*" >&2
  exit 1
}

validate_version() {
  [[ "$1" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]]
}

read_env_value() {
  local key="$1"
  sed -n "s/^${key}=//p" "$env_file" | tail -n 1
}

write_env_value() {
  local key="$1"
  local value="$2"
  local temporary
  temporary="$(mktemp "${deploy_dir}/.env.XXXXXX")"
  awk -v key="$key" -v value="$value" '
    BEGIN { found = 0 }
    $0 ~ "^" key "=" { print key "=" value; found = 1; next }
    { print }
    END { if (!found) print key "=" value }
  ' "$env_file" > "$temporary"
  chmod 600 "$temporary"
  mv -- "$temporary" "$env_file"
}

# Configure Compose from the base and optional observability overlay.
compose_env_args=(--env-file "$env_file")
compose_file_args=(-f "$compose_file")
if [[ -f "$observability_env_file" ]]; then
  [[ -f "$observability_compose_file" ]] \
    || fail "Compose de observabilidade não encontrado: ${observability_compose_file}"
  compose_env_args+=(--env-file "$observability_env_file")
  compose_file_args+=(-f "$observability_compose_file")
fi

compose() {
  docker compose "${compose_env_args[@]}" "${compose_file_args[@]}" "$@"
}

wait_until_healthy() {
  local attempt
  local health
  for attempt in $(seq 1 36); do
    if compose exec -T proxy wget -qO /dev/null http://frontend:80 \
      && health="$(compose exec -T proxy wget \
        --header='X-Forwarded-Proto: https' \
        --header='Host: labon.nmvr.me' \
        -qO- http://backend:8080/api/System/health 2>/dev/null)" \
      && [[ "$health" == *'"status":"healthy'* ]]; then
      return 0
    fi
    sleep 5
  done
  return 1
}

# --- infra sync begin ---
# Sincroniza infra/observability e infra/management a partir da tag implantada.
# Os arquivos .env existentes nunca são sobrescritos, o conteúdo atual vai para
# um backup antes da cópia e nada que a release removeu é apagado do host.
repository="${LABON_GITHUB_REPOSITORY:-ifpebj-ti/lab-solos}"
infra_sync_enabled="${LABON_SYNC_INFRA:-1}"
infra_dirs=(observability management)
infra_backup_root="${LABON_INFRA_BACKUP_DIR:-${deploy_dir}/.infra-backups}"
infra_backups_keep="${LABON_INFRA_BACKUPS_KEEP:-5}"
infra_backup_dir=""

infra_archive_url() {
  printf '%s' "${LABON_INFRA_ARCHIVE_URL:-https://github.com/${repository}/archive/refs/tags/${target_version}.tar.gz}"
}

restore_infra_backup() {
  local name
  [[ -n "$infra_backup_dir" && -d "$infra_backup_dir" ]] || return 0
  for name in "${infra_dirs[@]}"; do
    [[ -d "${infra_backup_dir}/${name}" ]] || continue
    mkdir -p "${deploy_dir}/infra/${name}"
    cp -a "${infra_backup_dir}/${name}/." "${deploy_dir}/infra/${name}/"
  done
}

prune_infra_backups() {
  local keep="$infra_backups_keep"
  local entries=()
  local index
  [[ "$keep" =~ ^[0-9]+$ ]] && (( keep >= 1 )) || keep=5
  [[ -d "$infra_backup_root" ]] || return 0
  mapfile -t entries < <(find "$infra_backup_root" -mindepth 1 -maxdepth 1 -type d | sort)
  for (( index = 0; index < ${#entries[@]} - keep; index++ )); do
    rm -rf -- "${entries[$index]}"
  done
}

apply_infra_release() {
  local staging="$1"
  local archive="${staging}/release.tar.gz"
  local extracted="${staging}/extracted"
  local name
  local patterns=()
  local present=()

  mkdir -p "$extracted"
  curl --fail --silent --show-error --location --retry 3 \
    --output "$archive" "$(infra_archive_url)" || return 1
  tar -tzf "$archive" > "${staging}/members.txt" || return 1

  for name in "${infra_dirs[@]}"; do
    if grep -q -E "^[^/]+/infra/${name}/" "${staging}/members.txt"; then
      present+=("$name")
      patterns+=("*/infra/${name}/*")
    else
      log "A release ${target_version} não traz infra/${name}; o diretório do host fica como está"
    fi
  done
  (( ${#present[@]} > 0 )) || return 0

  tar -xzf "$archive" --same-permissions --no-same-owner --strip-components=1 \
    -C "$extracted" --wildcards "${patterns[@]}" || return 1
  # O .env é local de cada host: o que veio na release nunca substitui o existente.
  find "$extracted" -name .env -type f -delete

  infra_backup_dir="${infra_backup_root}/$(date -u +%Y%m%dT%H%M%SZ)-${target_version}"
  (umask 077 && mkdir -p "$infra_backup_dir") || return 1
  for name in "${present[@]}"; do
    if [[ -d "${deploy_dir}/infra/${name}" ]]; then
      cp -a "${deploy_dir}/infra/${name}" "${infra_backup_dir}/" || return 1
    fi
  done

  for name in "${present[@]}"; do
    if ! { mkdir -p "${deploy_dir}/infra/${name}" \
      && cp -a "${extracted}/infra/${name}/." "${deploy_dir}/infra/${name}/"; }; then
      restore_infra_backup
      return 1
    fi
  done
  prune_infra_backups
  log "infra/observability e infra/management sincronizadas com a tag ${target_version}; backup em ${infra_backup_dir}"
}

sync_infra() {
  local staging
  local status=0
  if [[ "$infra_sync_enabled" != "1" ]]; then
    log "Sincronização de infra desativada (LABON_SYNC_INFRA=${infra_sync_enabled})"
    return 0
  fi
  staging="$(mktemp -d "${deploy_dir}/.infra-sync.XXXXXX")" || return 1
  apply_infra_release "$staging" || status=$?
  rm -rf -- "$staging"
  return "$status"
}
# --- infra sync end ---

[[ -f "$compose_file" ]] || fail "Compose não encontrado: ${compose_file}"
[[ -f "$env_file" ]] || fail "Arquivo de ambiente não encontrado: ${env_file}"
validate_version "$target_version" || fail "Versão inválida: ${target_version:-vazia}"

exec 9> "$lock_file"
flock -n 9 || fail "Outro deploy está em execução"

if [[ -f "$state_file" ]] && [[ "$(tr -d '\r\n' < "$state_file")" == "$target_version" ]]; then
  log "A versão ${target_version} já está implantada"
  exit 0
fi

frontend_image="$(read_env_value LABON_FRONTEND_IMAGE)"
backend_image="$(read_env_value LABON_BACKEND_IMAGE)"
frontend_image="${frontend_image:-ghcr.io/ifpebj-ti/lab-solos-frontend}"
backend_image="${backend_image:-ghcr.io/ifpebj-ti/lab-solos-backend}"
previous_version=""
if [[ -f "$state_file" ]]; then
  previous_version="$(tr -d '\r\n' < "$state_file")"
fi

docker compose version >/dev/null || fail "Docker Compose indisponível; verifique DOCKER_CONFIG e as permissões do serviço"
compose config --quiet || fail "Configuração de produção inválida"

log "Validando imagens da release ${target_version}"
docker manifest inspect "${frontend_image}:${target_version}" >/dev/null
docker manifest inspect "${backend_image}:${target_version}" >/dev/null

log "Sincronizando a infraestrutura da release ${target_version}"
sync_infra || fail "Falha ao sincronizar a infraestrutura da release ${target_version}; nenhum contêiner foi alterado"
compose config --quiet || {
  restore_infra_backup
  fail "Configuração inválida após sincronizar a release ${target_version}; arquivos anteriores restaurados"
}

rollback() {
  local failure_status=$?
  trap - ERR
  if validate_version "$previous_version"; then
    log "Falha na ${target_version}; revertendo para ${previous_version}"
    restore_infra_backup || log "AVISO: não foi possível restaurar infra/observability e infra/management" >&2
    export LABON_IMAGE_VERSION="$previous_version"
    compose pull frontend backend
    compose up -d db frontend backend proxy
    if wait_until_healthy; then
      write_env_value LABON_IMAGE_VERSION "$previous_version"
      printf '%s\n' "$previous_version" > "$state_file"
      log "Rollback para ${previous_version} concluído"
    else
      log "ERRO: rollback para ${previous_version} não ficou saudável" >&2
    fi
  else
    log "ERRO: não existe versão anterior válida para rollback" >&2
  fi
  exit "$failure_status"
}

trap rollback ERR
export LABON_IMAGE_VERSION="$target_version"
log "Baixando imagens ${target_version} do GHCR"
compose pull frontend backend
compose up -d db frontend backend proxy
wait_until_healthy

write_env_value LABON_IMAGE_VERSION "$target_version"
printf '%s\n' "$target_version" > "$state_file"
chmod 600 "$state_file"
trap - ERR

log "Release ${target_version} implantada e validada"
compose ps
