# Gestão com Portainer CE

Overlay opcional (`infra/management/compose.yml`) sobre `docker-compose-prod.yml`. O Portainer fica numa rede `internal`, não publica portas (apenas `expose: 9443`) e só é acessado por túnel SSH.

Por que não usar o port forwarding do Bastion: ele só alcança IP e porta da VNIC do host, e os contêineres não publicam portas no host. Por isso o acesso é uma sessão SSH com encaminhamento local (`-L`) até o IP interno do contêiner.

## Ativação (em /opt/labon)

1. Crie o segredo (0600) e o `.env`:
   `install -m 0600 /dev/null /opt/labon/secrets/portainer-admin-password` e grave uma senha forte nele.
   `cp infra/management/.env.example infra/management/.env`
2. Suba o serviço:

```sh
docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env --env-file /opt/labon/infra/management/.env -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml up -d portainer
```

## Túnel de acesso

1. Abra a sessão SSH: com o Bastion gerenciado (`oci bastion session create-managed-ssh ...`, usando o OCID do seu bastion e a sua chave pública) ou SSH direto com a chave do operador.
2. No host, obtenha o IP interno de cada contêiner:

```sh
docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' <contêiner>
```

3. Na máquina do operador, abra o túnel (use o IP da rede `management` para o Portainer e o da rede de observabilidade para o Grafana):

```sh
ssh -L 9443:<ip-portainer>:9443 -L 3000:<ip-grafana>:3000 <host>
```

Acesse `https://localhost:9443` (Portainer, certificado autoassinado) e `http://localhost:3000` (Grafana). Usuário inicial do Portainer: `admin`, senha do arquivo configurado.

## Reversão

```sh
docker compose --env-file /opt/labon/.env --env-file /opt/labon/infra/observability/.env --env-file /opt/labon/infra/management/.env -f docker-compose-prod.yml -f infra/observability/compose.yml -f infra/management/compose.yml stop portainer
```

Para remover os dados: `docker compose ... rm -f portainer` e `docker volume rm` do volume `portainer_data`.
