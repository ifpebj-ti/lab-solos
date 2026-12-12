![Container CI](https://github.com/ifpebj-ti/lab-solos/actions/workflows/container-ci.yml/badge.svg)
[![coverage-lines](https://raw.githubusercontent.com/ifpebj-ti/lab-solos/coverage/coverage-lines.svg)](https://github.com/ifpebj-ti/lab-solos/actions/workflows/container-ci.yml?query=branch%3Adevelop)
[![coverage-branches](https://raw.githubusercontent.com/ifpebj-ti/lab-solos/coverage/coverage-branches.svg)](https://github.com/ifpebj-ti/lab-solos/actions/workflows/container-ci.yml?query=branch%3Adevelop)
[![code-quality](https://raw.githubusercontent.com/ifpebj-ti/lab-solos/coverage/quality.svg)](https://github.com/ifpebj-ti/lab-solos/security/quality)
[![vulnerabilities](https://raw.githubusercontent.com/ifpebj-ti/lab-solos/coverage/vulnerabilities.svg)](https://github.com/ifpebj-ti/lab-solos/security)
![Container Release](https://github.com/ifpebj-ti/lab-solos/actions/workflows/container-release.yml/badge.svg)
![License](https://img.shields.io/github/license/ifpebj-ti/lab-solos)
![Last Commit](https://img.shields.io/github/last-commit/ifpebj-ti/lab-solos)
![Top Languages](https://img.shields.io/github/languages/top/ifpebj-ti/lab-solos)
![Repo Size](https://img.shields.io/github/repo-size/ifpebj-ti/lab-solos)
![Contributors](https://img.shields.io/github/contributors/ifpebj-ti/lab-solos)
![Open Issues](https://img.shields.io/github/issues/ifpebj-ti/lab-solos)
![Forks](https://img.shields.io/github/forks/ifpebj-ti/lab-solos)
![Stars](https://img.shields.io/github/stars/ifpebj-ti/lab-solos)
![Version](https://img.shields.io/github/v/tag/ifpebj-ti/lab-solos)


# Labon - Sistema de Controle de Insumos de Laboratório de Química

## Sobre o Labon
Labon é um sistema web completo para o gerenciamento de insumos e reagentes em laboratórios de química. Desenvolvido para atender laboratórios que precisam de um controle rigoroso e eficiente de materiais, o Labon oferece uma interface intuitiva e funcionalidades detalhadas que facilitam o monitoramento de estoque, a gestão de permissões de usuários, o registro de retiradas e a análise de consumo de insumos.

Este software foi projetado para ser adaptável a diferentes contextos laboratoriais, permitindo que administradores configurem o sistema de acordo com as necessidades específicas de cada ambiente, seja em instituições de ensino, centros de pesquisa ou laboratórios industriais.

## Tecnologias Utilizadas

O projeto utiliza um conjunto de tecnologias modernas para garantir um desempenho confiável e uma experiência de usuário agradável:

### Front-end

O frontend usa Tailwind CSS 4, com requisitos de navegador Safari 16.4+, Chrome 111+ e Firefox 128+, conforme o [guia oficial de compatibilidade](https://tailwindcss.com/docs/upgrade-guide#browser-requirements). A validação automatizada de interface e segurança utiliza Chromium; ela não comprova testes em todos esses navegadores.

![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-grey?style=for-the-badge&logo=tailwind-css&logoColor=38B2AC) ![TypeScript](https://img.shields.io/badge/typescript-%23007ACC.svg?style=for-the-badge&logo=typescript&logoColor=white) ![ViteJS](https://img.shields.io/badge/Vite-646CFF?style=for-the-badge&logo=vite&logoColor=white)
### Back-end

![.NET 8](https://img.shields.io/badge/.NET-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=csharp&logoColor=white)

### Banco de Dados

![PostgreSQL](https://img.shields.io/badge/PostgreSQL-316192?style=for-the-badge&logo=postgresql&logoColor=white)

### Testes

![XUnit](https://img.shields.io/badge/XUnit-5E5349?style=for-the-badge&logo=xunit&logoColor=white)

## Cobertura de testes

Os badges `coverage-lines` e `coverage-branches` mostram o menor resultado entre frontend e backend para a mesma revisão e execução. O badge de branches fica vermelho abaixo de 90%, o mesmo limite do gate; uma medição inválida aparece como indisponível. Os badges são atualizados automaticamente pela `Container CI` após um push confiável em `develop`; execuções de PR não recebem permissão de escrita.

Meta e gate de qualidade: pelo menos 90% de cobertura de branches em cada módulo, frontend e backend, avaliados separadamente e sem calcular média; um módulo abaixo de 90% reprova a CI, mesmo que o outro esteja acima. O limiar fica em `branchesMinimumPercent` da [política de cobertura](.github/quality/coverage-policy.json), lida pelo gate e pelo badge de branches. Há ainda um gate de componentes críticos: os arquivos do [inventário de críticos](.codex/docs/specs/qualidade-critica-e-acessibilidade/inventario.json) precisam somar pelo menos 90% de branches em cada módulo (`criticalBranchesMinimumPercent` da mesma política), verificado por [`check_critical_coverage.py`](.github/scripts/check_critical_coverage.py). Cobertura de linhas continua visível como informação e não altera a aprovação. No backend, a medida usada pelo gate e pelo badge copia `coveredbranches` e `totalbranches` do `Summary.json` do ReportGenerator, que também compõe o artefato HTML, incluindo todos os assemblies desse sumário sem filtro adicional. A decisão usa a razão exata, sem arredondamento. Os coletores incluem fontes de produção elegíveis mesmo sem visitas e excluem testes, código gerado, migrações e artefatos de build: [coleta do frontend](.github/scripts/collect_frontend_coverage.py) e [coleta do backend](.github/scripts/collect_backend_coverage.py).

Para conferir os detalhes, abra uma execução de [Container CI em `develop`](https://github.com/ifpebj-ti/lab-solos/actions/workflows/container-ci.yml?query=branch%3Adevelop), consulte o job `Coverage policy` e baixe o artefato `coverage-html`. Ele contém os relatórios HTML de frontend e backend, os sumários e a identidade de origem (`SHA`, `run_id` e `run_attempt`). Os artefatos ficam disponíveis por 30 dias, conforme as permissões de leitura do repositório. Relatório ausente, inválido ou de outra execução reprova o gate; o badge não reaproveita um valor antigo.

## Qualidade e vulnerabilidades

O badge `code-quality` mostra a nota do [painel de Code Quality](https://github.com/ifpebj-ti/lab-solos/security/quality) do GitHub registrada por um mantenedor em [`code-quality-rating.json`](.github/quality/code-quality-rating.json), com data, commit analisado e fonte. A cor segue a pior nota entre a geral e as categorias: verde a partir de "Good", vermelho abaixo disso e cinza (indisponível) sem registro válido. O painel analisa o ramo padrão `main`, não `develop`. A captura datada e a nota por categoria ficam em [docs/entregas/unidade-2/code-quality](docs/entregas/unidade-2/code-quality/README.md). O badge `vulnerabilities` soma os alertas abertos de Dependabot e de code scanning e leva à [visão geral de segurança](https://github.com/ifpebj-ti/lab-solos/security), que reúne as duas fontes. Os dois são gerados pela `Container CI` no mesmo push confiável em `develop` que atualiza os badges de cobertura, com permissão `security-events: read` apenas nesse job; se a API de alertas falhar, o badge aparece como indisponível e a publicação continua.

## Contribuição
Para a contribuição do projeto foi adotado o fluxo de trabalho Trunk Based. 
Visualizar o passo a passo em: [Fluxo de Contribuição](https://github.com/ifpebj-ti/lab-solos/blob/main/CONTRIBUTING.md)

## Wiki
Indice versionado do manual de uso: [Manual de uso do LabOn](docs/manual/README.md).
Para mais informações e documentação do projeto, acesse nossa [Wiki](https://github.com/ifpebj-ti/lab-solos/wiki).

## Gestão do Projeto

O desenvolvimento, a qualidade e os indicadores do LabOn são acompanhados no [GitHub Project — LabOn: Desenvolvimento e Qualidade](https://github.com/orgs/ifpebj-ti/projects/41/views/1). O Project #41 é privado e exige uma conta autorizada. O recorte e o acesso de um perfil de avaliação não foram verificados nesta entrega; consulte a [validação da Unidade 1](docs/entregas/unidade-1/validacao.md).

## Apresentações semanais

Os reports semanais do projeto estão disponíveis em [LabOn Presentation](https://lab-on-presentation.vercel.app/).

## Equipe e papéis

| Integrante (2026.2) | Papéis | Responsabilidades |
|---|---|---|
| Nathan Maciel | PO, DevSecOps, UI/UX e desenvolvimento fullstack | Priorização, frontend, API, banco, testes, segurança e infraestrutura |

O histórico das equipes anteriores permanece na [Wiki](https://github.com/ifpebj-ti/lab-solos/wiki).

## Telas e referências visuais

O [sistema publicado](https://labon.nmvr.me), aprovado pelo cliente como referência do produto, e as [telas documentadas no manual](docs/manual/README.md) permitem consultar a interface. Não há protótipo independente aprovado. Os seis fluxos principais do sistema são: acesso e cadastro; empréstimo e devolução; materiais e estoque; consulta e acompanhamento; equipe e turma; conta e credenciais. Os [sprint reports](https://lab-on-presentation.vercel.app/) detalham as demonstrações feitas em cada período.

## Execução local e produção

Pré-requisitos: Git e Docker com Docker Compose. O frontend usa React, TypeScript e Vite; a API usa ASP.NET Core 8 e o banco PostgreSQL 15.

Em desenvolvimento, copie [.env.example](.env.example) para `.env.dev`, substitua os valores sintéticos e execute:

```bash
docker compose --env-file .env.dev -f docker-compose-dev.yml config --quiet
docker compose --env-file .env.dev -f docker-compose-dev.yml up -d --build
```

Com as portas do exemplo, o frontend está em `http://localhost:8081` e a API em `http://localhost:8080/api/`. Configure SMTP para executar a recuperação de senha por e-mail.

Em produção, copie [.env.prod.example](.env.prod.example) para `.env.prod`, configure credenciais, domínio/DNS e uma versão existente no GHCR. Consulte o [guia de execução, configuração e operação](https://github.com/ifpebj-ti/lab-solos/wiki/Guia-de-Execução-e-Configuração-com-Docker-e-Docker-Compose) e o [procedimento OCI](infra/oci/README.md) antes do deploy. Na VM, o atualizador usa `/opt/labon/.env`; use esse caminho para a configuração de produção quando adotar o timer.

A API também precisa dos arquivos secretos indicados por `AUTHENTICATION_THROTTLE_KEY_FILE` e `RECOVERY_ENCRYPTION_KEYS_FILE`. Eles não são placeholders: gere-os fora do repositório, mantenha uma cópia protegida junto ao backup do banco e disponibilize os mesmos valores a todas as instâncias. A aplicação valida essa configuração ao iniciar e falha fechada se estiver ausente ou inválida. A política CORS de produção não autoriza clientes de outra origem; a CSP do frontend é entregue pelo Caddy. Consulte o [runbook de proteção e autenticação](.codex/docs/specs/protecao-acesso-autenticacao/operacao.md) para limites, rotação, migração, saturação e reversão.

```bash
docker compose --env-file .env.prod -f docker-compose-prod.yml config --quiet
docker compose --env-file .env.prod -f docker-compose-prod.yml up -d
```

Os exemplos validam nomes e estrutura; os placeholders não são credenciais de operação. Não versione os arquivos preenchidos.

## Entregas, segurança e contribuição

Consulte o [changelog](CHANGELOG.md), as [releases](https://github.com/ifpebj-ti/lab-solos/releases) e o [guia de contribuição](CONTRIBUTING.md).

Acompanhe a [validação da Unidade 2](docs/entregas/unidade-2/validacao.md), com a matriz de issues, evidências e pendências observadas em 2026-11-30.

Abra uma issue antes do PR. Use [Relato de bug](.github/ISSUE_TEMPLATE/bug.md) para registrar uma falha, com passos de reprodução ou o comportamento observado. Use [Proposta de melhoria](.github/ISSUE_TEMPLATE/melhoria.md) para sugerir uma funcionalidade ou aprimorar um fluxo existente. Em ambos os modelos, descreva o contexto e o resultado esperado e inclua critérios de aceitação verificáveis. Vincule a issue na descrição do PR.

Os scans Trivy incluem vulnerabilidades altas e críticas, mesmo quando não há correção disponível. O relatório completo é publicado na pipeline e o gate bloqueia esses achados. A situação do Dependabot deve ser consultada na data da entrega; ausência de alertas não substitui a modelagem de ameaças ou os testes de autorização.

Licença: [Apache 2.0](LICENSE).

