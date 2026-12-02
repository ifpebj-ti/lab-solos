export const DEMO_CASES = Object.freeze([
  {
    flowId: 'access-registration',
    file: 'critical/registration-approval.spec.ts',
    title:
      'cadastra pela interface, aprova como Mentor responsável e acessa depois',
  },
  {
    flowId: 'loan-return',
    file: 'critical/loans.spec.ts',
    title:
      'devolve pelo vínculo ou pela administração, preserva estoque e consulta autoria',
  },
  {
    flowId: 'materials-stock',
    file: 'critical/product-alerts.spec.ts',
    title:
      'classifica o inventário em Meus Produtos e Alertas e restringe acesso no celular',
  },
  {
    flowId: 'consultation-follow-up',
    file: 'critical/consultation-follow-up.spec.ts',
    title:
      'mentor consulta o perfil e histórico do mentorado vinculado pela interface',
  },
  {
    flowId: 'team-class',
    file: 'critical/team-class.spec.ts',
    title: 'mentor vê apenas o mentorado vinculado em Minha Turma',
  },
  {
    flowId: 'account-credentials',
    file: 'credential-lifecycle.spec.ts',
    title:
      'credenciais: login habilitado aceita conta do cenário e recusa senha inválida',
  },
]);

export const FLOW_CATALOG = Object.freeze([
  {
    id: 'access-registration',
    label: 'Acesso e cadastro',
    profiles: ['Mentor', 'Mentorado', 'Administrador'],
    testId: 'registration-approval',
    evidenceType: 'real-playwright-ui-e2e',
  },
  {
    id: 'loan-return',
    label: 'Empréstimo e devolução',
    profiles: ['Mentorado', 'Mentor', 'Administrador'],
    testId: 'loan-return-stock-audit',
    evidenceType: 'real-playwright-ui-e2e',
  },
  {
    id: 'materials-stock',
    label: 'Materiais e estoque',
    profiles: ['Administrador'],
    testId: 'product-alerts-inventory',
    evidenceType: 'real-playwright-ui-e2e',
  },
  {
    id: 'consultation-follow-up',
    label: 'Consulta e acompanhamento',
    profiles: ['Mentor'],
    testId: 'mentor-linked-history',
    evidenceType: 'real-playwright-ui-e2e',
  },
  {
    id: 'team-class',
    label: 'Equipe e turma',
    profiles: ['Mentor'],
    testId: 'mentor-linked-class',
    evidenceType: 'real-playwright-ui-e2e',
  },
  {
    id: 'account-credentials',
    label: 'Conta e credenciais',
    profiles: ['Administrador'],
    testId: 'credential-login',
    evidenceType: 'real-playwright-ui-e2e',
  },
]);
