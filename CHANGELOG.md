# Changelog

As entregas relevantes são registradas aqui e nas [releases do GitHub](https://github.com/ifpebj-ti/lab-solos/releases). As versões anteriores permanecem consultáveis nas respectivas releases. Ao preparar uma entrega, mova os itens de "Não publicado" para a versão correspondente e vincule issues e PRs.

## Não publicado

- Corrigir a classificação de notificações de validade para usar o relógio injetado e não marcar produtos próximos do vencimento como vencidos ([#512](https://github.com/ifpebj-ti/lab-solos/issues/512)).
- Aplicar gate mínimo de 70% em branches por módulo e publicar badges automáticos de linhas e branches, além de relatórios HTML de frontend e backend ([#505](https://github.com/ifpebj-ti/lab-solos/issues/505)).

- Padronizar exibição e seleção das datas civis de produtos no formato brasileiro, com contratos ISO e validação consistente ([#507](https://github.com/ifpebj-ti/lab-solos/issues/507), [#508](https://github.com/ifpebj-ti/lab-solos/issues/508)).
- Consolidar os 11 PRDs com cadastro e listagem de produtos químicos e vidrarias, alertas de validade e estoque, empréstimos, contas e sessões, notificações e auditoria, proteção de API e proxy, gates de segurança e governança de evidências.


## [2.7.2](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.2) — 2026-09-29

- Completar os artefatos da primeira entrega: exemplos de ambiente, template de issue, README, convenções de contribuição e revisão documental da Wiki ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Incluir vulnerabilidades sem correção nos scans de imagens e corrigir a leitura de proteção de branches por rulesets ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Substituir a imagem Debian do runtime da API por ASP.NET 8.0.30 Ubuntu Chiseled Extra, preservando ICU e fusos horários e removendo os pacotes associados às críticas encontradas no scan completo ([#425](https://github.com/ifpebj-ti/lab-solos/issues/425)).
- Modelo de ameaças importável no OWASP Threat Dragon e documentação correspondente ([#422](https://github.com/ifpebj-ti/lab-solos/issues/422), [#423](https://github.com/ifpebj-ti/lab-solos/pull/423)).

## [2.7.1](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.1) — 2026-09-23

- Corrigir a acentuação no texto da recuperação de senha ([#417](https://github.com/ifpebj-ti/lab-solos/pull/417), [#418](https://github.com/ifpebj-ti/lab-solos/pull/418)).

## [2.7.0](https://github.com/ifpebj-ti/lab-solos/releases/tag/2.7.0) — 2026-09-23

- Reformular a interface do LabOn, com temas, componentes compartilhados, responsividade e feedback de operações ([#414](https://github.com/ifpebj-ti/lab-solos/issues/414), [#415](https://github.com/ifpebj-ti/lab-solos/pull/415), [#416](https://github.com/ifpebj-ti/lab-solos/pull/416)).
