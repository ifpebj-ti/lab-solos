# Cenários de carga controlada

Os cenários são somente GET: `health` consulta `/api/System/health`; `products` consulta a primeira página de `/api/Produtos` com conta e dados sintéticos. Execute cada cenário separadamente para obter volume, p95 e taxa de erro por cenário. Os testes locais de contrato não fazem requisições e **não** comprovam desempenho da aplicação.

## Pré-condições

- Ambiente de ensaio isolado e identificado, sem dados reais, com autorização operacional, versão/SHA/imagem identificados, observabilidade e capacidade verificadas. Não presumir que produção está autorizada ou isolada.
- k6 instalado no operador; nenhum segredo em comandos, argumentos, URLs ou relatório. Configure `TOKEN` somente na variável de ambiente de uma sessão privada e remova-o depois. Não use `--http-debug`, `--log-output` nem saídas que incluam cabeçalhos ou corpo.
- Defina `BASE_URL` como origem HTTP(S) sem caminho, credenciais, query ou fragmento. Somente `localhost`, `127.0.0.1` e `[::1]` são reconhecidos como locais; qualquer outro host exige `ALLOW_REMOTE=yes` após verificação do ambiente. `products` exige token sintético; em destino remoto, o token só é aceito com HTTPS.
- Para `products`, garanta registros sintéticos e uma identidade de teste com permissão de leitura; a API não precisa criar ou alterar registros durante este ensaio. A resposta é descartada e redirecionamentos são proibidos.

## Limites e interrupção

Padrão: 1 usuário virtual por 30 segundos, com pausa de um segundo após cada requisição. O operador pode usar `VUS` entre 1 e 10 e `DURATION_SECONDS` entre 15 e 120. A taxa de requisições depende da latência; não é uma taxa fixa. O timeout por requisição é 5 segundos. O limiar de erro HTTP é inferior a 5%; a avaliação começa após 5 segundos e pode abortar o teste. Isso não substitui monitoramento humano: interrompa com **Ctrl+C** se houver degradação ou efeitos inesperados. Ajuste a janela e os limites ao ambiente e observe CPU, memória, disco e banco no mesmo intervalo. Resultados de requisições interrompidas podem ficar incompletos.

## Comandos de exemplo

No PowerShell, com stack isolada local já preparada:

```powershell
$env:BASE_URL = 'http://localhost:8080'
$env:SCENARIO = 'health'
$env:VUS = '1'
$env:DURATION_SECONDS = '30'
k6 run infra/testing/load/scenarios.js
```

Para a consulta autenticada, obtenha o token sintético pelo fluxo seguro do ambiente e configure-o em `TOKEN` sem o inserir no histórico de comandos. Depois:

```powershell
$env:SCENARIO = 'products'
k6 run infra/testing/load/scenarios.js
Remove-Item Env:TOKEN -ErrorAction SilentlyContinue
```

Para um host não local, após confirmar isolamento e autorização, defina também `$env:ALLOW_REMOTE = 'yes'`; não inclua credenciais na origem. Para cada execução, capture a linha JSON final: `requests`, `p95_ms` e `error_rate` (fração de 0 a 1; `null` significa sem amostra). Ela não inclui URL, resposta ou token. Registre também nome do cenário, ambiente, SHA/imagem, início e fim reais, VUs, duração, interrupções e observações de recursos no relatório. Não interprete uma interrupção ou ausência de amostras como sucesso; correlacione com os sinais do mesmo intervalo e relate os limites do diagnóstico.

## Validação sem carga

```powershell
python -m unittest discover -s .github/scripts/tests -p test_load_scenarios.py -v
k6 inspect -e BASE_URL=http://localhost:8080 infra/testing/load/scenarios.js
```

`k6 inspect` valida carregamento e opções; não substitui ensaio integrado nem mede desempenho.

## Ensaio isolado em VM de recuperação

O mesmo runner pode medir uma stack E2E descartável em uma VM Linux de recuperação. Execute-o como processo no host com k6 1.8.2 no `PATH`; não rode k6 em um container separado, pois os encaminhamentos de consulta ficam somente em `127.0.0.1` no host. Antes da execução, confirme pelo menos 2,8 GiB de memória disponível, 25 GiB de disco livre e saúde dos serviços públicos. O mínimo considera o perfil anterior, que mediu cerca de 2,3 GiB disponíveis durante os cenários sem reinícios. Pare a execução ao observar erro de serviço, reinício ou degradação pública. O overlay remove todas as portas publicadas, usa redes Docker internas e aplica limites explícitos de CPU/memória aos serviços sintéticos.

```bash
export GITHUB_SHA='<sha de 40 caracteres da fonte revisada>'
export OBSERVABILITY_LAB_ENVIRONMENT='oci-recovery-vm-isolated-compose'
python3 -B .github/scripts/run_observability_load_lab.py
```

O alvo de k6 permanece `127.0.0.1:18080`, encaminhado pelo runner aos containers privados da stack sintética; ele nunca é o domínio público do LabOn. A telemetria de recursos vem do host de recuperação enquanto os serviços públicos continuam ativos. O relatório identifica `oci_vm_measurement=true` e `environment=oci-recovery-vm-isolated-compose`; isso diferencia a medição do host OCI das medições em CI e não atribui à stack sintética o desempenho da aplicação pública. Não executar se o preflight falhar ou se os serviços públicos estiverem degradados; interromper e remover o projeto descartável ao observar pressão ou efeito inesperado.

## Laboratório integrado em CI

O workflow `Observability load lab` roda em PRs para `develop` e em pushes `codex/**` que alterem o runner, os arquivos Compose, a observabilidade, a carga ou o backend. Usa um runner Linux descartável. Ele constrói a aplicação e sobe `docker-compose-e2e.yml` com o overlay de observabilidade e `docker-compose-observability-lab.yml`. O seeder cria somente conta e produto sintéticos no Postgres efêmero. Os cenários `health` e `products` rodam em sequência, cada um com **5 VUs por 30 segundos** e origem fixa `http://127.0.0.1:18080`; o token de produtos fica apenas no ambiente do processo k6. O perfil OCI de recuperação permanece em 1 VU por 15 segundos por cenário; a ampliação de CI não altera esse perfil.

Prometheus (`127.0.0.1:9090`), Tempo (`127.0.0.1:3200`), Grafana (`127.0.0.1:3000`) e a API (`127.0.0.1:18080`) são consultados pelo loopback do runner. Relays temporários encaminham essas conexões para IPs dos containers validados dentro das redes internas; o Compose não publica portas no host e os containers não têm gateway de saída. O runner confirma que o acesso anônimo ao Grafana é negado, que o contador de requisições cresce durante os cenários, e registra amostras de CPU, carga e memória do host. Também faz uma requisição sintética ao health da API, verifica o mesmo identificador no trace do Tempo e nos logs do backend e descarta as respostas brutas.

O único artefato publicado é um resumo agregado com SHA testado, intervalos UTC geral e por cenário, volume, p95 e erros por cenário, sinais do host, negação de acesso anônimo e confirmação do trace/correlação. O ID de trace incluído é sintético; corpos, spans, logs, tokens e senhas não são publicados. A retenção do artefato é de sete dias. O Compose e seus volumes são removidos mesmo quando a execução falha.

Esse laboratório verifica os contratos na stack sintética do runner. Ele não mede nem representa desempenho, capacidade ou disponibilidade da VM de produção. Para medir um ambiente implantado, siga as pré-condições e a autorização operacional acima e registre uma evidência separada.

## Ambiente publicado

Roteiro da T008 para `https://labon.nmvr.me`, somente em janela de baixo uso e com autorizacao operacional. Cada cenario roda tres vezes, de forma independente, com 1, 3 e 5 VUs por 60 s. Em destino nao local, `VUS` acima de 5 e rejeitado (`MAX_REMOTE_VUS`). O resumo final traz `requests`, `p95_ms`, `p99_ms` e `error_rate` (o k6 recebe `summaryTrendStats` com `p(99)`). `P95_MS` (opcional, em ms) acrescenta o limiar `p(95)<P95_MS`; sem a variavel, nao ha limiar de latencia. O limiar de erro (`rate<0.05`, `abortOnFail`) aborta a execucao e vale tambem no ambiente publicado.

`health` (sem autenticacao), com k6 local ou `docker run --rm -v "${PWD}/infra/testing/load:/load:ro" grafana/k6 run ... /load/scenarios.js`:

```powershell
k6 run -e BASE_URL=https://labon.nmvr.me -e ALLOW_REMOTE=yes -e SCENARIO=health -e VUS=1 -e DURATION_SECONDS=60 infra/testing/load/scenarios.js
```

`products` exige token de Mentorado. O script `Invoke-ProductsLoad.ps1` automatiza o fluxo e e executado pelo mantenedor: le `LABON_ADMIN_EMAIL` e `LABON_ADMIN_PASSWORD` de variaveis de ambiente definidas na propria sessao (nunca em arquivo versionado, argumento ou historico), cria a conta sintetica de Mentorado (`POST /api/Usuarios`, responsavel = Administrador), aprova (`PATCH /api/Usuarios/{id}/aprovar`), obtem o token (`POST /api/Auth/login`), roda `products` com 1, 3 e 5 VUs, imprime somente uma linha JSON agregada por execucao e, no `finally`, remove a conta (`DELETE /api/Usuarios/{id}`) e confirma a remocao, mesmo em caso de falha. Interrompe as execucoes restantes se `error_rate` passar de 0,05. Pode haver e-mail de notificacao ao Administrador pelo cadastro.

```powershell
$env:LABON_ADMIN_EMAIL = '<e-mail do Administrador>'
$secure = Read-Host 'Senha do Administrador' -AsSecureString
$env:LABON_ADMIN_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
./infra/testing/load/Invoke-ProductsLoad.ps1
Remove-Item Env:LABON_ADMIN_PASSWORD, Env:LABON_ADMIN_EMAIL
```

Sem k6 no PATH, o script usa a imagem `grafana/k6` via Docker. Registre as linhas JSON em `evidencias/T008.md`.