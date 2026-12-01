# Especificação técnica: Evidências e operação da Unidade 2

- Status: planejado
- PRD: `./prd.md`
- Atualizado em: 2026-11-30
- Validação de design: dispensada-pelo-usuário

## Estado atual e arquitetura proposta
`docs/manual/` contém fonte versionada; Wiki é destino publicado após revisão conforme `docs/manual/manutencao.md`. `infra/oci/README.md` descreve a operação. O cadastro exibe referência textual à política. `docs/entregas/unidade-1/validacao.md` é precedente para índice. Consolidar evidências por issue, sem declarar resultados ainda não observados. `README.md` referencia índice final somente após revisão.

## Fluxos e componentes
RF-001: matriz de seis fluxos e índice de review; RF-002: inventário, procedimento e página pública vinculada ao cadastro após aprovação institucional; RF-003: revisão por jornada, manifesto e Wiki; RF-004: guia OCI e evidência sanitizada de ensaio; RF-005: índice final e verificação de acesso, CI e vulnerabilidades.

## Contratos e APIs
Nenhuma mudança de contrato de API prevista. Link do aviso deve responder sem autenticação e ser operável por teclado; dados e canal dependem de fonte institucional verificada.

## Dados e migrações
Nenhuma migração prevista. Usar dados sintéticos; não exportar logs ou credenciais sensíveis.

## Segurança, privacidade e permissões
Consulta de produção apenas leitura. Ensaio de reinício e deploy somente em ambiente preparado; não inferir retenções ou canal oficial. Perfil de avaliação é distinto da conta operacional.

## Falhas, observabilidade, disponibilização e reversão
Registrar acesso negado e ausência de evidências como pendências. Versão e ambiente identificados para cada demonstração. Reverter documentos e página pelo Git; publicação Wiki segue procedimento próprio de fonte aprovada.

## Estratégia TDD
Para mudança de comportamento criar teste falho de link acessível e anônimo, implementar mínimo, refatorar e repetir. Para investigação documental, verificar objetivamente ausência inicial, registrar fontes e executar validadores; não simular evidências nem falsificar RED. Verificações humanas são distintas de testes automáticos.

## Esteira de qualidade
| Área | Comando local | CI | Lacuna/ação |
|---|---|---|---|
| Documentos | `python -m unittest discover -s .github/scripts/tests -p "test_delivery_docs*.py" -v` | documentation-quality em PR | Wiki fixa e Docker necessários |
| Frontend | `npm --prefix frontend run test -- --run`; `npm --prefix frontend run lint`; `npm --prefix frontend run build` | container-ci em PR | Verificar testes focados do aviso |
| API | `dotnet test backend/Tests/Tests.csproj` | container-ci em PR | Sem mudança prevista |

## Matriz de rastreabilidade
| Requisito | Componentes | Testes/evidência |
|---|---|---|
| RF-001, CA-001 | matriz e índice de review | fontes, CI e demos reais |
| RF-002, CA-002, RNF-002 | cadastro e aviso | teste de link, teclado, aprovação institucional |
| RF-003, CA-003 | fonte manual e Wiki | validadores, revisão por jornada e sessões/dispensa |
| RF-004, CA-004 | guia OCI | checklist e logs sanitizados |
| RF-005, CA-005 | índice da Unidade 2 | auditoria de links e perfil de avaliação |
| RNF-001, RNF-003 | todos os relatórios | inspeção de dados e identificação de fontes |

## Alternativas e decisões
Preferir fontes existentes e índice versionado; não substituir confirmação institucional por suposição. Estado não comprovado permanece pendente.

## Riscos e perguntas abertas
Acesso do avaliador, critérios de painel, decisão de privacidade e autonomia requerem evidência externa; nenhuma aprovação é presumida.
