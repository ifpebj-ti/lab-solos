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
