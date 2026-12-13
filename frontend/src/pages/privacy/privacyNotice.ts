export type PrivacyBlock =
  | { type: 'paragraph'; text: string }
  | { type: 'list'; items: string[] }
  | { type: 'table'; headers: string[]; rows: string[][] };

export interface PrivacySection {
  id: string;
  title: string;
  blocks: PrivacyBlock[];
}

/**
 * Conteúdo estático do aviso de privacidade. Deve refletir
 * `docs/privacidade/aviso.md`; o contrato é verificado por
 * `.github/scripts/tests/test_privacy_notice_contract.py`.
 */
export const PRIVACY_NOTICE = {
  title: 'Aviso de Privacidade do LabOn',
  version: '1.0.0',
  status: 'aguardando aprovação',
  versionDate: '2026-12-13',
  controller: 'Instituto Federal de Pernambuco (IFPE)',
  contactEmail: 'controladoria@reitoria.ifpe.edu.br',
  contactSubject: 'Dados Pessoais – LGPD',
  falaBrUrl: 'https://falabr.cgu.gov.br/',
  sourceLabel: 'Proteção de Dados (LGPD) — IFPE',
  sourceUrl:
    'https://portal.ifpe.edu.br/acesso-a-informacao/protecao-de-dados-lgpd/',
  sections: [
    {
      id: 'controlador',
      title: '1. Quem é o controlador',
      blocks: [
        {
          type: 'paragraph',
          text: 'O Instituto Federal de Pernambuco (IFPE) é o controlador dos dados pessoais tratados no LabOn. Ele decide por que e como esses dados são usados.',
        },
        {
          type: 'paragraph',
          text: 'A Controladoria do IFPE atende pedidos sobre dados pessoais. Use um destes canais:',
        },
        {
          type: 'list',
          items: ['E-mail: `controladoria@reitoria.ifpe.edu.br`', 'Fala.BR'],
        },
        {
          type: 'paragraph',
          text: 'Em ambos, escreva o assunto "Dados Pessoais – LGPD".',
        },
      ],
    },
    {
      id: 'o-que-e',
      title: '2. O que é o LabOn',
      blocks: [
        {
          type: 'paragraph',
          text: 'O LabOn é um sistema para gerenciar o laboratório: contas, empréstimos de materiais e avisos aos usuários.',
        },
      ],
    },
    {
      id: 'dados',
      title: '3. Dados, finalidades e categorias',
      blocks: [
        {
          type: 'table',
          headers: ['Categoria', 'Dados', 'Para que usamos'],
          rows: [
            [
              'Conta e perfil',
              'Nome, e-mail, telefone (opcional), data de ingresso, papel e situação da conta. Vínculo de responsável. Para perfil acadêmico: instituição, cidade e curso.',
              'Criar e administrar a conta e aplicar permissões.',
            ],
            [
              'Credenciais, sessões e recuperação de acesso',
              'Hash da senha, identificador de sessão protegido por hash, pedido de recuperação com conteúdo cifrado e prazo de validade.',
              'Entrar no sistema, manter a sessão e recuperar o acesso.',
            ],
            [
              'Empréstimos',
              'Quem pediu, quem aprovou, datas, estado e itens.',
              'Pedir, aprovar, acompanhar e devolver materiais.',
            ],
            [
              'Notificações',
              'Destinatário, mensagem, referência ao objeto e estado ou data de leitura.',
              'Avisar sobre eventos e mostrar o que foi lido.',
            ],
            [
              'Troca de e-mail',
              'Endereço em referência protegida, aviso cifrado, estado e prazos.',
              'Avisar sobre a troca e impedir o reuso do endereço por um período curto.',
            ],
            [
              'Auditoria, diagnóstico e segurança',
              'Autor e recurso, evento, horário, resultado, código de correlação e endereço IP. Podem existir campos antigos.',
              'Rastrear ações administrativas e investigar falhas e incidentes.',
            ],
            [
              'Logs de infraestrutura',
              'Registros técnicos dos serviços. Podem conter dados que dependem da configuração.',
              'Operar e diagnosticar o sistema.',
            ],
          ],
        },
      ],
    },
    {
      id: 'compartilhamento',
      title: '4. Com quem compartilhamos',
      blocks: [
        {
          type: 'paragraph',
          text: 'Operadores tratam dados em nome do IFPE e seguem suas instruções.',
        },
        {
          type: 'table',
          headers: ['Operador', 'O que faz com os dados'],
          rows: [
            [
              'Oracle Cloud Infrastructure (OCI)',
              'Hospeda a máquina virtual onde ficam o sistema e o banco de dados.',
            ],
            [
              'Serviço de e-mail (SMTP)',
              'Entrega mensagens de recuperação de acesso e aviso de troca de e-mail.',
            ],
          ],
        },
        {
          type: 'paragraph',
          text: 'Outros fornecedores não tratam dados dos titulares. O GitHub (GHCR) só guarda as imagens de software. Não há venda de dados.',
        },
      ],
    },
    {
      id: 'retencao',
      title: '5. Por quanto tempo guardamos',
      blocks: [
        {
          type: 'paragraph',
          text: 'Estes prazos são o critério inicial, tirado do código atual. O IFPE pode revê-los.',
        },
        {
          type: 'list',
          items: [
            'Sessões: até 60 minutos sem uso e no máximo 8 horas. Sessões expiradas são removidas.',
            'Auditoria obrigatória: 365 dias.',
            'Diagnóstico: 30 dias.',
            'Troca de e-mail: carência de 7 dias. Avisos ficam até 30 dias.',
            'Logs de infraestrutura: rotação por tamanho (10 MB, 3 arquivos). Não há prazo em dias.',
            'Conta, empréstimos, notificações e recuperação de acesso: o código usa prazos ou exclusão lógica em alguns fluxos. Não há prazo geral aprovado. Suposição: o IFPE definirá esses prazos.',
          ],
        },
        {
          type: 'paragraph',
          text: 'Descarte: dados vencidos são apagados ou anonimizados. Cópias de segurança podem guardar dados por mais tempo. Suposição: o tempo exato nas cópias ainda não foi verificado.',
        },
      ],
    },
    {
      id: 'direitos',
      title: '6. Seus direitos',
      blocks: [
        { type: 'paragraph', text: 'Pela LGPD (Art. 18), você pode pedir:' },
        {
          type: 'list',
          items: [
            'confirmação de que tratamos seus dados;',
            'acesso aos dados;',
            'correção de dados incompletos, errados ou desatualizados;',
            'anonimização, bloqueio ou eliminação de dados desnecessários ou excessivos;',
            'portabilidade;',
            'eliminação de dados tratados com seu consentimento;',
            'informação sobre com quem compartilhamos os dados;',
            'informação sobre a possibilidade de não dar consentimento e suas consequências;',
            'revogação do consentimento.',
          ],
        },
        {
          type: 'paragraph',
          text: 'Alguns pedidos podem ter limites legais, como a guarda obrigatória de registros.',
        },
      ],
    },
    {
      id: 'pedidos',
      title: '7. Como fazer um pedido',
      blocks: [
        {
          type: 'paragraph',
          text: 'Envie o pedido pelo e-mail `controladoria@reitoria.ifpe.edu.br` ou pelo Fala.BR. Use o assunto "Dados Pessoais – LGPD". Para sua segurança, a Controladoria pode pedir que você comprove quem é. Não envie senhas.',
        },
        {
          type: 'paragraph',
          text: 'Os prazos de resposta seguem a lei aplicável ao IFPE. Suposição: a Controladoria confirma esses prazos na aprovação.',
        },
      ],
    },
    {
      id: 'versao',
      title: '8. Versão e aprovação',
      blocks: [
        {
          type: 'list',
          items: [
            'Versão: 1.0.0',
            'Status: aguardando aprovação',
            'Data da versão: 2026-12-13',
            'Aprovador: **[PENDENTE]** nome e cargo da pessoa autorizada pelo IFPE',
            'Data da aprovação: a registrar na aprovação (T002)',
          ],
        },
        {
          type: 'paragraph',
          text: 'O aviso só vale depois de preencher o aprovador e a data da aprovação e de trocar o status para "aprovado".',
        },
      ],
    },
  ] as PrivacySection[],
} as const;
