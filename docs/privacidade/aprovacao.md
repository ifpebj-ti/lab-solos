# Registro de aprovação do Aviso de Privacidade do LabOn

- Aprovador: Nathan, responsável pelo projeto LabOn (mantenedor do repositório `ifpebj-ti/lab-solos`)
- Cargo: Responsável pelo projeto LabOn
- Data: 2026-12-13
- Versão aprovada: 1.1.0
- Prazos confirmados: confirmação e acesso, imediato em formato simplificado ou em até 15 dias (LGPD, Art. 19, I e II); correção, 15 dias; exclusão e anonimização, 30 dias. Detalhes em [procedimento-titulares.md](procedimento-titulares.md).

## Natureza da aprovação

Decisão de produto de 2026-12-13: não haverá aprovação da Controladoria do IFPE para o aviso. O aprovador é o responsável pelo projeto LabOn.

- O aviso é mantido pela equipe do projeto LabOn.
- O aviso ainda não teve manifestação da Controladoria do IFPE. Esta aprovação não a substitui e não atesta conformidade jurídica.
- O canal oficial do IFPE para titulares (`controladoria@reitoria.ifpe.edu.br` e Fala.BR, assunto "Dados Pessoais – LGPD") continua indicado no aviso.
- Se a Controladoria se manifestar, o aviso e o procedimento passam por nova versão, e este registro ganha uma nova linha no histórico.

## Histórico de versões

| Versão | Data | Situação | Observação |
|---|---|---|---|
| 1.0.0 | 2026-12-13 | Não aprovada, nunca publicada | Texto da T001, que previa aprovação da Controladoria. Substituída pela 1.1.0. |
| 1.1.0 | 2026-12-13 | Aprovada pelo responsável do projeto | Inclui a ressalva sobre a Controladoria (seções 1, 7 e 8), os prazos do procedimento na seção 7 e o aprovador na seção 8. |

## Revisão dos prazos e do canal (2026-12-13)

- Acesso e confirmação: conferem com o Art. 19, I e II, da LGPD (Lei 13.709/2018).
- Correção (15 dias) e exclusão/anonimização (30 dias): a lei remete os prazos a regulamento (Art. 18, §5º) e não fixa prazo geral. São escolha do projeto, mantidas como estavam na proposta da T005.
- Poder público: o Art. 23, §3º, manda observar a legislação específica (Habeas Data, Lei 9.784/1999 e Lei de Acesso à Informação). Ela pode prevalecer sobre os prazos acima.
- Fala.BR: `https://falabr.cgu.gov.br/` responde com redirecionamento permanente (301) para a página inicial da plataforma. Endereço mantido.
- Canais: conferidos na página de Proteção de Dados (LGPD) do IFPE em 2026-12-13.

## Verificação

`.github/scripts/tests/test_privacy_notice_contract.py` falha se este registro faltar, se a versão aprovada diferir da de `aviso.md` ou se a ressalva sobre a Controladoria sumir do aviso e da página.
