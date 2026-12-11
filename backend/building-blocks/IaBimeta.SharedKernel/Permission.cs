namespace IaBimeta.SharedKernel;

/// <summary>
/// Permissões explícitas da plataforma. O Identity decide quais concessões dão quais permissões; os demais módulos
/// só perguntam se o contexto da operação tem a permissão sobre o recurso (<see cref="AccessPolicy"/>).
/// </summary>
public enum Permission
{
    /// <summary>Ler uma organização. Sem ela, a organização responde como se não existisse.</summary>
    OrganizationRead = 1,

    /// <summary>Criar organizações no tenant. Só existe com concessão de escopo do tenant.</summary>
    OrganizationCreate = 2,

    /// <summary>Ler unidades e setores de uma organização.</summary>
    StructureRead = 3,

    /// <summary>Criar e alterar unidades e setores de uma organização.</summary>
    StructureManage = 4,

    /// <summary>Ler os usuários com acesso a uma organização.</summary>
    UserRead = 5,

    /// <summary>Criar usuários e conceder ou revogar papéis em uma organização.</summary>
    UserManage = 6,

    /// <summary>Consultar a trilha de auditoria do tenant. Só existe com concessão de escopo do tenant.</summary>
    AuditRead = 7,

    /// <summary>Ler as sessões de atendimento e o histórico de mensagens de uma organização.</summary>
    ConversationRead = 8,

    /// <summary>Alterar o estado de uma sessão (transferir, devolver à IA, encerrar) e pedir reenvio de resposta que falhou.</summary>
    ConversationManage = 9,

    /// <summary>
    /// Operação de máquina para máquina (webhook, worker, turno de IA). NUNCA é concedida a usuário: só um contexto de
    /// sistema, criado pelo host, a tem. Protege os comandos que alimentam o estado da conversa (ingestão, turno e
    /// resposta da IA) de serem chamados por uma sessão de usuário.
    /// </summary>
    SystemOperation = 10,

    /// <summary>Alterar as configurações do tenant (por exemplo, o idioma padrão). Só existe com concessão de escopo do tenant.</summary>
    TenantSettingsManage = 11,

    /// <summary>Ler as contas, os números (instâncias de canal) e as unidades autorizadas de uma organização. Nunca dá acesso ao valor de uma credencial.</summary>
    ChannelRead = 12,

    /// <summary>Cadastrar contas e números, definir credenciais, autorizar unidades, mudar padrões e a situação dos canais de uma organização.</summary>
    ChannelManage = 13,

    /// <summary>Ler as filas de atendimento de uma organização e os atendentes de cada fila.</summary>
    QueueRead = 14,

    /// <summary>Criar filas, pausá-las ou retomá-las e gerir os atendentes de cada fila de uma organização.</summary>
    QueueManage = 15,

    /// <summary>Ler as conexões, as operações e o histórico de execuções do motor de integração de uma organização. Nunca dá acesso ao valor de um segredo.</summary>
    IntegrationRead = 16,

    /// <summary>Cadastrar e configurar conexões, definir segredos, criar e publicar operações e habilitar ou desabilitar integrações (ADR 0035).</summary>
    IntegrationManage = 17,

    /// <summary>Testar uma conexão e executar, como teste, operações de LEITURA. Nunca executa escrita.</summary>
    IntegrationTest = 18,

    /// <summary>Executar operações de LEITURA de integração em nome de uma pessoa.</summary>
    IntegrationExecute = 19,

    /// <summary>Executar e confirmar operações de integração que ALTERAM dados no sistema externo. Distinta de <see cref="IntegrationExecute"/> de propósito (autorização explícita de escrita).</summary>
    IntegrationExecuteWrite = 20,

    /// <summary>Ler os fluxos do chatbot visual (rascunhos e versões publicadas) de uma organização (ADR 0037). Nunca dá acesso a conteúdo de cliente.</summary>
    WorkflowRead = 21,

    /// <summary>Criar e editar rascunhos de fluxo de uma organização.</summary>
    WorkflowManage = 22,

    /// <summary>Publicar, aposentar e ativar fluxos de uma organização. Distinta de <see cref="WorkflowManage"/> de propósito: quem edita não coloca no ar.</summary>
    WorkflowPublish = 23,

    /// <summary>Simular fluxos (sem chamada real a IA, sistema externo ou canal).</summary>
    WorkflowTest = 24,

    /// <summary>Administrar as conexões de integração do Embedded (origens, chaves, identidades externas e sessões embutidas; ADR 0039). Só existe com concessão de escopo do tenant: quem administra a federação não é um atendente.</summary>
    EmbedManage = 25,

    /// <summary>
    /// Registrar e consultar o consentimento de contato (ADR 0041) e decidir os casos de possível revogação de uma organização. Por papel (gestor e administrador da organização), aplicada no backend. NUNCA entra em
    /// <c>EmbeddedSessionPolicy.AllowedPermissions</c>: a sessão embutida não a recebe, mesmo de um usuário gestor, e o sistema externo nunca a concede.
    /// </summary>
    ConsentManage = 26,

    /// <summary>Ativar e desativar usuários humanos de uma organização (Etapa 01). Desativar impede o acesso, libera a vaga e preserva o histórico.</summary>
    UserStatusManage = 27,

    /// <summary>Atribuir papéis acima de Atendente e personalizar as permissões individuais de um usuário (Etapa 01). Distinta de <see cref="UserManage"/> de propósito: quem cadastra atendentes não altera permissões administrativas.</summary>
    UserPermissionManage = 28,

    // ---- Plataforma BImeta (Etapa 02, ADR 0043). SÓ existem no tenant técnico da plataforma: nunca são concedidas nem calculadas em uma empresa contratante. ----

    /// <summary>Consultar as empresas contratantes, a situação operacional e a ocupação de vagas (agregados, nunca usuários nem conversas).</summary>
    PlatformTenantRead = 30,

    /// <summary>Cadastrar empresas e provisionar o primeiro administrador.</summary>
    PlatformTenantCreate = 31,

    /// <summary>Alterar os dados cadastrais permitidos de uma empresa.</summary>
    PlatformTenantUpdate = 32,

    /// <summary>Alterar o limite contratado de usuários e a habilitação de novos cadastros.</summary>
    PlatformTenantQuotaManage = 33,

    /// <summary>Reemitir o token de primeiro acesso do administrador inicial que ainda não concluiu a admissão.</summary>
    PlatformFirstAdminManage = 34,

    /// <summary>Suspender e reativar empresas.</summary>
    PlatformTenantSuspend = 35,

    /// <summary>Cadastrar, alterar, ativar e desativar operadores da plataforma, emitir primeiro acesso e revogar sessões deles.</summary>
    PlatformOperatorManage = 36,

    /// <summary>Atribuir o perfil de administrador da plataforma e personalizar as permissões individuais dos operadores.</summary>
    PlatformPermissionManage = 37,

    /// <summary>Consultar a auditoria administrativa da plataforma.</summary>
    PlatformAuditRead = 38,

    /// <summary>Consultar a visão geral (indicadores agregados).</summary>
    PlatformOverviewRead = 39,

    // ---- Provedores de inteligência artificial do tenant (Etapa 05). Escopo do TENANT (não de organização); só o administrador do tenant as tem por padrão. Nenhuma dá acesso ao valor de uma credencial. ----

    /// <summary>Consultar a configuração de IA do tenant: provedores, modelos autorizados, situação das credenciais e resultados dos diagnósticos.</summary>
    AiSettingsRead = 40,

    /// <summary>Escolher o provedor e o modelo padrão da IA do tenant.</summary>
    AiSettingsManage = 41,

    /// <summary>Cadastrar, substituir e remover credenciais de provedores de IA do tenant (BYOK).</summary>
    AiCredentialManage = 42,

    /// <summary>Executar o teste de CONECTIVIDADE de um provedor (sem geração de texto e sem consumo de tokens).</summary>
    AiConnectivityTest = 43,

    /// <summary>Executar o teste de GERAÇÃO de IA com mensagem sintética (pode gerar cobrança no provedor comercial). Distinta de propósito do teste de conectividade.</summary>
    AiGenerationTest = 44,

    // ---- Estrutura empresarial (Etapa 06). ----

    /// <summary>Ativar e desativar organizações, unidades e setores (com motivo). Com escopo de organização: vale para a organização e suas estruturas; nunca ascendente.</summary>
    StructureStatusManage = 45,

    // ---- Supervisão de filas (Etapa 06, H06-FUN-01). ----

    /// <summary>
    /// Supervisionar as filas de uma organização SÓ PARA LEITURA: consultar o conteúdo dos atendimentos (conversa, mensagens e anexos) das filas em que o usuário não tem restrição de participação, dentro da abrangência empresarial dele. Não
    /// opera, não transfere, não gere filas nem substitui <see cref="QueueManage"/>. Exige também <see cref="QueueRead"/>. Se o usuário participa de alguma fila da organização, a leitura fica restrita às filas dele (restrição explícita prevalece). Nunca
    /// entra em <c>EmbeddedSessionPolicy.AllowedPermissions</c>.
    /// </summary>
    QueueSupervise = 46,

    // ---- Gestão comercial da plataforma (Etapa 07.2A, DE-E07-H17 e H22). SÓ no tenant técnico. Registros PREPARATÓRIOS: nenhuma destas permissões altera limite, vagas, usuários, sessões ou situação de empresa. ----

    /// <summary>Consultar tabelas comerciais, contratos preparatórios, condições, histórico comercial, simulações e a ocupação AGREGADA de vagas (sem dado individual).</summary>
    PlatformCommercialRead = 50,

    /// <summary>Criar e versionar tabelas comerciais, editar rascunhos, publicar versões (irreversível), definir a padrão e arquivar.</summary>
    PlatformPriceTableManage = 51,

    /// <summary>Preparar, alterar e descartar contratos comerciais PREPARATÓRIOS (sem ativação nem efeito operacional).</summary>
    PlatformContractManage = 52,

    /// <summary>Registrar, programar o encerramento e cancelar condições especiais (desconto percentual, desconto fixo ou mensalidade negociada) de contratos preparatórios.</summary>
    PlatformDiscountManage = 53,

    /// <summary>Consultar a auditoria comercial da plataforma (eventos de tabelas, contratos e condições, sem valores).</summary>
    PlatformCommercialAuditRead = 54,
}
