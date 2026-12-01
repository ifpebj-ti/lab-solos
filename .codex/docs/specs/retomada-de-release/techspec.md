# Especificação técnica: Preparação e retomada de releases

- Status: planejado
- PRD: `./prd.md`
- Atualizado em: 2026-11-30
- Validação de design: dispensada pelo usuário, com decisões registradas abaixo.

## Resumo técnico

Corrigir a seleção de artefatos de intenção e prova para execução completa e reexecução apenas de jobs falhos; preparar o changelog em uma etapa anterior à publicação, revisável por PR; manter verificação de identidade de todos os canais e falhar de forma segura diante de evidência insuficiente.

## Estado atual

`container-release.yml` recebe merge em `main` ou despacho manual e serializa publicações. `prepare` publica `release-intent-${github.run_attempt}` e, quando disponível, prova recuperada; `finalize-release` baixa nomes da tentativa corrente. Ao reexecutar apenas jobs falhos, `prepare` pode permanecer bem-sucedido na tentativa anterior, portanto os nomes esperados na tentativa atual podem não existir. O log da tentativa 2 de [46497768142](https://github.com/ifpebj-ti/lab-solos/actions/runs/46497768142/attempts/2) confirma ausência de `release-intent-2`; a hipótese causal requer teste do contrato e inspeção dos jobs. Na tentativa 1, o passo de verificação/publicação reporta `gh: Not Found (HTTP 404)`; identificar qual chamada e condição produziu o erro antes de afirmar causa. `check_release_changelog.py` apenas valida um cabeçalho já presente no SHA publicado. `release_publication_sequence.py` valida intenção, prova, canais e decisões de recuperação; não substituí-lo por publicação cega.

A linha de base das skills mudou: `backend/backend.sln` inclui `Tests.csproj`, frontend tem Vitest, e `Container CI` roda em PRs para `develop`, executando `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` e actionlint. O workflow de publicação real é pós-merge em `main` ou manual, e não é um gate pré-merge.

## Arquitetura proposta

1. Diagnosticar primeiro a tentativa 1 por evidências de logs, código na revisão executada e consultas somente leitura aos recursos, sem inventar causas.
2. Preparador determinístico de changelog roda sobre arquivo local em branch de contribuição, aceita versão SemVer/data explícitas, move texto de “Não publicado” para um cabeçalho canônico e preserva bytes significativos, links e histórico. Deve rejeitar ausência/vazio, duplicidade, entradas inválidas e inconsistência, sem escrita parcial; uma segunda aplicação idêntica deve ser segura ou recusar sem modificar. A saída é revisada no PR antes da integração à revisão publicada. Evitar commit automático após criação da tag, que produziria SHA divergente.
3. O produtor expõe nomes ou IDs de artefatos efetivamente persistidos como saídas de `prepare` e `promote-version`; o consumidor utiliza as saídas do produtor, não a tentativa do consumidor. Confirmar no contrato GitHub e testes que outputs de jobs reutilizados permanecem disponíveis em reexecução parcial. Se não for garantido, localizar artefato por run e tentativa de origem validada, falhando fechado em ambiguidade; nunca inferir intenção de tag existente. Conferir também origem da prova em caminhos de build e recuperação.
4. Corrigir o 404 somente após diagnóstico e testar estado de release rascunho/publicada com API apropriada e erros distintos; não tratar indiscriminadamente 404 como autorização para publicar. Manter checks independentes para ref Git, release e digests, evitando regravação de tags.

## Fluxos e componentes

`.github/scripts/prepare_release_changelog.py` e testes puros preparam versão; `.github/workflows/container-release.yml` e `.github/scripts/tests/test_container_release_workflow.py` definem contrato de origem dos artefatos e publicação; `.github/scripts/release_publication_sequence.py` e seus testes preservam a segurança de recuperação. Guia operacional descreve integração e evidências.

## Contratos e APIs

Entrada de preparação: caminho, versão SemVer canônica e data ISO explícita; saída determinística no arquivo solicitado ou erro sem alteração. Não concatenar conteúdo não confiável em shell. Artefatos contêm intenção com `repository`, `run_id`, `event`, `version`, `sha`, `change_type`, `release` e prova com identidade igual e digests das duas imagens e plataformas. Rejeitar prova divergente ou artefato ausente/ambíguo. Registro de execução identifica tentativas e nomes de origem, sem credenciais.

## Dados e migrações

Não há migração de banco. CHANGELOG é versionado; provas são artefatos com retenção existente de 90 dias e manifesto anexado à release. Não reescrever o histórico nem reapontar tags.

## Segurança, privacidade e permissões

Permissões mínimas existentes: leitura em preparação e escrita limitada à finalização. Não expor tokens. Toda recuperação confronta intenção com prova e estado observado antes de escrever; erro de autorização ou consulta inconclusiva interrompe a operação.

## Falhas, observabilidade e operação

Registrar erro, passo, tentativa, run, versão, SHA e origem do artefato; não registrar payloads secretos. Distinguir artefato expirado, inexistente e ambíguo; não criar nova intenção diante de ausência. O runbook descreve investigação e medidas seguras, além de limitar o alcance da evidência.

## Compatibilidade, disponibilização e reversão

A validação do cabeçalho continua protegendo releases existentes. O preparador não altera arquivos sem invocação explícita. Reverter os commits restaura o workflow anterior, mas não desfaz publicações externas; investigar qualquer estado parcial e nunca mover tags.

## Estratégia TDD e pirâmide de testes

### RED

Criar testes unitários para preservação, rejeições e repetição; testes de contrato do workflow modelam reexecução parcial, produtor da tentativa anterior, prova de origem e falhas de identidade; acrescentar reprodução do 404 depois de identificar sua causa. Registrar falhas iniciais reais.

### GREEN

Implementar alteração mínima em cada componente, mantendo checks de identidade e sem efeitos externos no teste.

### REFACTOR

Eliminar duplicação com testes verdes, mantendo seleção determinística e falha fechada; verificar publicação e recuperação em ambiente autorizado.

## Esteira de qualidade

| Área | Comando local | Verificação de CI | Lacuna/ação |
|---|---|---|---|
| Contratos Python | `python -m unittest discover -s .github/scripts/tests -p "test_*.py" -v` | Container CI no PR para develop | Confirmar que os novos testes são descobertos. |
| Workflow | `actionlint .github/workflows/container-ci.yml .github/workflows/container-release.yml` | Container CI instala actionlint e verifica ambos | Se actionlint não estiver instalado localmente, registrar e usar execução CI. |
| Release real | Execução controlada conforme runbook | `Container Release` após integração ou despacho | Publicação real e retomada exigem execução separada; testes não são prova externa. |

## Matriz de rastreabilidade

| Requisito | Componentes | Testes | Evidência |
|---|---|---|---|
| RF-001, CA-001, CA-002 | Preparador e CHANGELOG | Unitários: preservação, vazio, duplicação, SemVer/data e repetição | Saída revisável e CI |
| RF-002, CA-003 | Workflow e verificação de canais | Contratos e integração simulada | Execução real com SHA e digests |
| RF-003, CA-004, CA-005 | Workflow, intenção e prova | Contratos por tentativa e sequência parcial/conflitante | Falha simulada e retomada real |
| RF-004, CA-006 | Diagnóstico e guia | Inspeção dos logs e passos | Documento e links sanitizados |
| RNF-001, CA-002–CA-005 | Permissões e validação de identidade | Testes de rejeição | Logs sem segredos |
| RNF-002, CA-006, CA-007 | CI e testes | Descoberta unittest no PR | Resultado de CI e comandos |

## Alternativas e decisões

| Decisão | Alternativas | Recomendação | Escolha confirmada | Consequências |
|---|---|---|---|---|
| Changelog | Mutar após publicação ou preparar antes | Preparar antes, em PR | Autorização geral do usuário | Revisão e SHA permanecem coerentes; não pressupor aprovação humana. |
| Artefatos | Tentativa atual ou identidade do produtor | Usar origem efetiva validada | Autorização geral do usuário | Retomada parcial funciona sem enfraquecer integridade. |

## Riscos e mitigação

A falha 404 pode ter múltiplas causas; diagnosticar antes de corrigir. Um workflow executado em `main` pode gerar publicações reais: exercitar primeiro com testes isolados e não modificar tags existentes. Uma demonstração em ambiente simulado não comprova publicação real.

## Perguntas abertas

Nenhuma questão arquitetural bloqueante identificada. A possibilidade de validação real depende do estado e das permissões observadas e deve ser relatada sem simulação de sucesso.
