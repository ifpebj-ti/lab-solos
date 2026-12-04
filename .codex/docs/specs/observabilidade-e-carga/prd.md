# PRD: Observabilidade e teste de carga

- Status: parcial — #519 concluída após validação persistente no host público e promoção a main em 2026-12-04; #520 permanece parcial, com evidência sintética limitada.
- Responsável: não definido
- Atualizado em: 2026-12-04
- Validação de descoberta: dispensada pelo usuário, que autorizou decisões e pediu que não fossem feitas perguntas.
- Issues: [#519](https://github.com/ifpebj-ti/lab-solos/issues/519), [#520](https://github.com/ifpebj-ti/lab-solos/issues/520).

## Contexto e problema

O health check e o identificador de correlação existentes não oferecem ao operador séries de volume, duração e erros, nem uma consulta de traces. Também não há referência medida de carga e saturação. As issues solicitam diagnóstico verificável sem exposição de dados pessoais.

## Objetivo e métricas de sucesso

O operador consegue consultar métricas e um trace de requisição correlacionado aos logs e repetir cenários de carga controlados. O relatório identifica versão, intervalo, volume, p95, erros e recursos para cada cenário. Não se estabelece SLO de negócio nem se presume a capacidade da VM sem medição.

## Usuários e jornadas

Operador autorizado consulta sinais de uma requisição sintética e verifica recursos do ambiente; equipe de qualidade executa uma carga limitada e registra evidências e conclusões. Uma pessoa não autorizada não pode consultar os dados operacionais.

## Escopo

### Incluído

Métricas de requisições e recursos; trace com etapas e correlação; acesso restrito, retenção e guia operacional; cenários k6 reproduzíveis com dados sintéticos, interrupção, medições e relatório de gargalos.

### Fora de escopo

Capacidade garantida para produção, testes destrutivos, publicação de dados pessoais, monitoramento de usuários individuais e alterar regras de negócio.

## Requisitos funcionais

- **RF-001:** consultar volume, latência e erros por intervalo e recursos relevantes de VM e serviços.
- **RF-002:** consultar trace de requisição sintética com duração e etapas identificáveis, correlacionável com logs disponíveis.
- **RF-003:** restringir consulta operacional e documentar acesso, retenção, exclusões e diagnóstico.
- **RF-004:** executar cenários representativos reproduzíveis de carga controlada com dados sintéticos, volume, duração, pré-condições e limites de interrupção registrados.
- **RF-005:** registrar por cenário volume, p95, erro, recursos, versão e intervalo; identificar gargalos observados ou ausência no perfil testado e fundamentar sugestões.

## Requisitos não funcionais

- **RNF-001:** a coleta e as evidências excluem segredos, credenciais, corpos de requisição e dados pessoais; consulta exige autenticação e autorização.
- **RNF-002:** a execução limita carga e é interrompível; indisponibilidade da coleta deve ser explícita, sem alterar o resultado funcional da requisição.
- **RNF-003:** uma atualização ou reversão normal da aplicação preserva a configuração OTLP do backend, não remove nem interrompe os serviços da stack de observabilidade já implantada e mantém seus volumes persistentes consultáveis.

## Critérios de aceitação

### CA-001 — sinais (RF-001)
- Dado cenário controlado, quando o operador compara intervalos antes e durante a carga, então vê volume, latência, erros e recursos com intervalos identificados.

### CA-002 — trace e correlação (RF-002)
- Dado uma requisição sintética, quando o operador pesquisa seu identificador, então encontra trace com duração e etapas e a correlação com logs disponíveis.

### CA-003 — acesso e retenção (RF-003, RNF-001)
- Dado operador não autorizado, quando tenta consultar os sinais, então o acesso é negado; o guia descreve acesso autorizado, retenção e dados excluídos.

### CA-004 — execução controlada (RF-004, RNF-002)
- Dado ambiente identificado e dados sintéticos, quando o operador executa os comandos versionados, então os limites de volume, duração e interrupção são aplicáveis e reproduzíveis.

### CA-005 — análise (RF-005)
- Dado uma execução concluída, quando consulta o relatório, então encontra por cenário versão, intervalo, volume, p95, erros, recursos, critérios, evidências e conclusões limitadas ao perfil testado.

### CA-006 — falha e privacidade (RNF-001, RNF-002)
- Dado coleta indisponível, quando a aplicação atende uma requisição, então a falha de coleta é observável e não altera o contrato funcional; evidências não contêm credenciais, corpos ou dados pessoais.

### CA-007 — persistência entre releases (RNF-003)
- Dada a stack de observabilidade ativa, quando o timer implanta uma release da aplicação ou executa seu rollback, então a configuração OTLP do backend permanece aplicada e os serviços e volumes de observabilidade permanecem intactos e consultáveis.

## Estratégia de validação

Testes automatizados cobrem instrumentação, rejeição de acesso, sanitização e limites de cenários. Execução controlada fornece evidências sanitizadas dos sinais, trace, correlação e resumo k6. Não substituir uma observação real por resultado simulado.

## Dependências e riscos

Acesso operacional à VM e ambiente com dados sintéticos; recursos finitos e impacto sobre usuários reais. Uma implantação ou carga só se realiza após confirmar isolamento, capacidade e interrupção segura. Repositório e release implantada podem divergir; registrar SHA e versão.

## Suposições

Existe operador com acesso administrativo à VM e é possível criar ambiente controlado. A confirmação ocorrerá antes da execução; caso contrário, registrar bloqueio sem alegar cumprimento.

## Perguntas abertas

Nenhuma decisão de produto pendente; capacidade, ambiente e sinais existentes devem ser constatados na execução, não presumidos.

## Decisões da validação de descoberta

| Decisão | Recomendação | Resposta | Impacto |
|---|---|---|---|
| Descoberta interativa | Examinar ambiente e limites antes da implantação | Dispensada por solicitação explícita | Hipóteses e evidências reais permanecem obrigatórias. |
