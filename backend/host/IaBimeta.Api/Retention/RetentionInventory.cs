namespace IaBimeta.Api.Retention;

/// <summary>A natureza dos dados de uma tabela, para a política de retenção (ADR 0025).</summary>
internal enum DataClass
{
    /// <summary>Estado operacional sem valor de negócio depois de um prazo: o expurgo por política atua aqui (e só aqui).</summary>
    Technical,

    /// <summary>Dado pessoal ou conteúdo de cliente/colaborador: nenhum expurgo automático; depende de decisão jurídica e das regras de referência.</summary>
    Personal,

    /// <summary>Registro de referência (trilha de auditoria, consumo de IA): não se apaga por prazo; o que se pode fazer (pseudonimizar) depende de decisão jurídica.</summary>
    LegalRecord,

    /// <summary>Cadastro e configuração do tenant: não expira por tempo; sai com o encerramento da empresa, por procedimento próprio.</summary>
    Configuration,

    /// <summary>Controle do próprio banco (histórico de migrations).</summary>
    Infrastructure,
}

/// <summary>
/// O inventário das tabelas do banco com a classe de cada uma. Toda tabela precisa estar aqui: um teste falha quando uma tabela nova aparece sem classificação, para a decisão de retenção nunca ser esquecida. O
/// inventário é só LEITURA (relatório): classificar uma tabela como pessoal não cria expurgo, e classificá-la como técnica só vale se houver tarefa de expurgo registrada.
/// </summary>
internal static class RetentionInventory
{
    /// <summary>
    /// As tarefas de expurgo que agem sobre OBJETOS do armazenamento privado (e não sobre as linhas de uma tabela técnica). Cada uma é uma EXCEÇÃO nomeada e decidida: o objeto expira, mas a linha do banco (dado
    /// pessoal) nunca é apagada por prazo. Hoje: o conteúdo dos arquivos que o atendente enviou (ADR 0031). O teste de inventário exige que toda tarefa seja de uma tabela técnica OU esteja aqui.
    /// </summary>
    public static readonly IReadOnlySet<string> ObjectStoreTasks = new HashSet<string>(StringComparer.Ordinal) { "conversations.outbound-attachment-objects", "conversations.inbound-attachment-objects" };

    /// <summary>Tabelas classificadas que só existem em certas configurações (o índice semântico exige o pgvector e o modo ligado): a classificação existe sempre, a tabela nem sempre.</summary>
    public static readonly IReadOnlySet<string> OptionalTables = new HashSet<string>(StringComparer.Ordinal) { "knowledge.semantic_texts", "knowledge.__ef_migrations_history" };

    public static readonly IReadOnlyDictionary<string, (DataClass Class, string Note)> Tables = new Dictionary<string, (DataClass, string)>(StringComparer.Ordinal)
    {
        // Técnicas (expurgadas por política)
        ["identity.sessions"] = (DataClass.Technical, "sessões vencidas ou revogadas; só o hash do token"),
        ["identity.password_reset_tokens"] = (DataClass.Technical, "tokens de redefinição encerrados; só o hash"),
        ["identity.login_throttles"] = (DataClass.Technical, "contadores de falha de login parados"),
        ["identity.launch_tickets"] = (DataClass.Technical, "tickets de uso único do Embedded (ADR 0039): só hashes, identificadores e instantes; valem segundos"),
        ["identity.integration_nonces"] = (DataClass.Technical, "nonces das chamadas assinadas do Embedded (anti-replay): só identificadores e instantes"),
        ["conversations.outbox_message"] = (DataClass.Technical, "eventos processados; mortos ficam até reenfileirar ou descartar com autorização"),
        ["channels.outbox_message"] = (DataClass.Technical, "o payload do evento do canal carrega o texto do cliente; mortos ficam até reenfileirar ou descartar com autorização"),
        ["channels.inbox_message"] = (DataClass.Technical, "marcas de idempotência (só identificadores)"),
        ["agents.inbox_message"] = (DataClass.Technical, "marcas de idempotência (só identificadores)"),
        ["agents.semantic_decisions"] = (DataClass.Technical, "decisões da resposta por similaridade (ADR 0034): só números e códigos por turno (similaridade, desfecho, latência), nenhum texto de cliente"),
        ["agents.faq_suggestions"] = (DataClass.Technical, "sugestões da IA local para o FAQ (ADR 0034), conteúdo derivado de conversas e já redigido de dados pessoais; só as JÁ DECIDIDAS expiram (90 dias); as pendentes esperam a revisão"),
        ["workflows.inbox_message"] = (DataClass.Technical, "marcas de idempotência (só identificadores)"),
        ["workflows.outbox_message"] = (DataClass.Technical, "retomada do Agents após a drenagem de fluxos (ADR 0038): só o identificador da sessão; mortos ficam até reenfileirar ou descartar com autorização"),
        ["workflows.flow_instances"] = (DataClass.Technical, "instâncias de fluxo do chatbot visual (ADR 0037 e 0038) JÁ ENCERRADAS: só identificadores, estados e códigos (as variáveis e o conteúdo dos efeitos são apagados no encerramento); as ativas nunca expiram por prazo"),
        ["workflows.flow_steps"] = (DataClass.Technical, "passos de uma instância de fluxo (nó e desfecho): só identificadores e códigos"),
        ["workflows.flow_effects"] = (DataClass.Technical, "efeitos de uma instância de fluxo (tipo, estado e código); o conteúdo cifrado é apagado no encerramento"),
        ["contact_center.inbox_message"] = (DataClass.Technical, "marcas de idempotência (só identificadores)"),

        // Pessoais ou conteúdo de cliente (somente relatório)
        ["conversations.messages"] = (DataClass.Personal, "conteúdo das mensagens do cliente e das respostas"),
        ["conversations.message_translations"] = (DataClass.Personal, "traduções do conteúdo das mensagens"),
        ["conversations.message_attachments"] = (DataClass.Personal, "metadados dos arquivos do cliente e do atendente (nome, tipo, tamanho, hash); os bytes ficam no armazenamento privado de anexos, FORA do banco e do backup do banco (ADR 0028). O conteúdo do arquivo ENVIADO expira (ObjectStoreTasks, ADR 0031); a linha nunca é apagada por prazo"),
        ["conversations.contacts"] = (DataClass.Personal, "identificadores do contato (telefone, nome)"),
        ["conversations.conversations"] = (DataClass.Personal, "conversas do contato"),
        ["conversations.service_sessions"] = (DataClass.Personal, "atendimentos (numeração nunca reemitida: ADR 0012)"),
        ["conversations.handling_transitions"] = (DataClass.Personal, "histórico de IA/humano do atendimento"),
        ["conversations.session_transfers"] = (DataClass.Personal, "transferências do atendimento"),
        ["contact_center.queue_items"] = (DataClass.Personal, "atendimentos na fila (resumo e atribuição)"),
        ["contact_center.queue_item_history"] = (DataClass.Personal, "histórico do atendimento na fila"),
        ["contact_center.queue_operations"] = (DataClass.Personal, "operações dos atendentes (recibos)"),
        ["contact_center.agent_presences"] = (DataClass.Personal, "presença dos atendentes (colaboradores)"),
        ["channels.outbound_messages"] = (DataClass.Personal, "despacho das respostas (identificadores do provedor)"),
        ["agents.ai_turns"] = (DataClass.Personal, "turnos de IA ligados ao atendimento"),
        ["agents.knowledge_gaps"] = (DataClass.Personal, "lacunas do FAQ (ADR 0030): hash com segredo do tenant de uma pergunta de cliente, contagem de datas e a decisão do administrador; nenhum texto de cliente"),
        ["agents.knowledge_gap_occurrences"] = (DataClass.Personal, "ocorrências das lacunas (ADR 0030): só REFERÊNCIAS ao atendimento, à conversa e à mensagem (o texto fica no Conversations); a referência a mensagem removida é tratada na revisão"),
        ["workflows.routing_decisions"] = (DataClass.Personal, "quem responde a cada atendimento (ADR 0038): só a referência à sessão, o dono (fluxo ou agente) e a ativação; nenhum conteúdo"),
        ["identity.users"] = (DataClass.Personal, "cadastro dos colaboradores (e-mail, nome, hash de senha)"),
        ["identity.user_organization_grants"] = (DataClass.Personal, "papéis dos colaboradores"),
        ["identity.user_permission_overrides"] = (DataClass.Personal, "ajustes individuais de permissão dos colaboradores (Etapa 01): só a diferença sobre o perfil, sem dado de cliente"),
        ["identity.tenant_user_policies"] = (DataClass.Configuration, "política de usuários da empresa (limite contratado e habilitação do cadastro; Etapa 01): dado da plataforma, sai com o encerramento da empresa"),
        ["identity.external_identities"] = (DataClass.Personal, "vínculo entre o usuário do ERP e o usuário interno (Embedded, ADR 0039): identificador externo e usuário"),
        ["identity.session_customer_grants"] = (DataClass.Personal, "clientes do ERP em foco numa sessão embutida (identificador opaco do cliente); morre com a sessão"),
        ["conversations.contact_external_links"] = (DataClass.Personal, "vínculo entre o cliente do sistema externo (identificador opaco) e o contato (ADR 0041): só identificadores, origem e autores; descobribilidade, nunca visibilidade; a desvinculação é lógica e a linha nunca é apagada por prazo. Retenção provisória, sem expurgo, até a avaliação jurídica e da LGPD antes da produção (D7)"),

        // Registros de referência (não se apagam por prazo)
        ["audit.audit_events"] = (DataClass.LegalRecord, "trilha de auditoria"),
        ["conversations.contact_consents"] = (DataClass.LegalRecord, "consentimento de contato por organização, telefone E.164 e finalidade (ADR 0040 e 0041): SOMENTE ACRÉSCIMO (o banco recusa UPDATE e DELETE), com origem, evidência e autor. Não se apaga por prazo; nenhuma pseudonimização sem decisão formal e ADR. Retenção provisória, sem prazo definido: a ausência de prazo NÃO autoriza retenção ilimitada e a política definitiva depende da avaliação jurídica e da LGPD antes da produção (D7)"),
        ["conversations.optout_reviews"] = (DataClass.LegalRecord, "ocorrência de possível saída do cliente e a decisão da pessoa autorizada sobre o consentimento (ADR 0041, E2.4): resolvida uma única vez (o banco recusa a segunda atualização e qualquer exclusão); guarda só o motivo, a palavra normalizada e o responsável, nunca o texto livre. Mesma retenção provisória do consentimento: sem prazo definido, sem expurgo, a política depende da avaliação jurídica e da LGPD (D7)"),
        ["contact_center.audit_outbox"] = (DataClass.LegalRecord, "auditoria pendente de entrega ao Audit"),
        ["identity.audit_outbox"] = (DataClass.LegalRecord, "auditoria do Embedded pendente de entrega ao Audit (E1-R): guardada na transação do consumo do ticket, entregue pelo Worker e apagada só depois da entrega"),
        ["identity.license_contract_history"] = (DataClass.LegalRecord, "histórico comercial dos contratos PREPARATÓRIOS (Etapa 07.2A): SOMENTE ACRÉSCIMO (o banco recusa UPDATE, DELETE e TRUNCATE), com instantâneo da composição, regra de cálculo, fuso comercial, operador e motivo. Sem prazo de retenção definido: a política pós-encerramento é a PI-04 (07.2B); a ausência de prazo NÃO autoriza exclusão"),
        ["tenancy.tenant_status_changes"] = (DataClass.LegalRecord, "histórico de situação da empresa (Etapa 02, ADR 0043): SOMENTE INCLUSÃO, com situação anterior e nova, motivo informado pelo operador da plataforma, operador e instante. Evidência de suspensão e reativação. Não se apaga por prazo; sem prazo de retenção definido: a ausência de prazo NÃO autoriza exclusão. Qualquer prazo ou pseudonimização do operador depende de decisão jurídica e de negócio. Sai só com o encerramento da empresa, por procedimento próprio"),
        ["ai_gateway.ai_requests"] = (DataClass.LegalRecord, "ledger de consumo de IA (a correlação com o atendimento é a parte a pseudonimizar)"),

        // Cadastro e configuração
        ["tenancy.tenants"] = (DataClass.Configuration, "empresas"),
        ["identity.license_price_tables"] = (DataClass.Configuration, "tabelas comerciais da plataforma (Etapa 07.2A): nome, moeda e situação; sem dado de cliente"),
        ["identity.license_price_table_versions"] = (DataClass.Configuration, "versões das tabelas comerciais: vigência, mínimo contratual e hash da composição; a publicada é imutável (gatilho)"),
        ["identity.license_price_bands"] = (DataClass.Configuration, "faixas progressivas das versões (quantidades e preço unitário); imutáveis na versão publicada"),
        ["identity.license_contracts"] = (DataClass.Configuration, "contratos comerciais PREPARATÓRIOS por empresa (Etapa 07.2A): só Em preparação ou Descartado, sem efeito operacional; nunca excluídos (descartados). Pós-encerramento: PI-04 (07.2B)"),
        ["identity.license_special_conditions"] = (DataClass.Configuration, "condições especiais dos contratos preparatórios (desconto ou mensalidade negociada, meses inteiros); nunca excluídas (canceladas ou encerradas)"),
        ["identity.integration_connections"] = (DataClass.Configuration, "conexões de integração do Embedded (ADR 0039): modo, origens permitidas e situação; nenhum segredo"),
        ["identity.integration_keys"] = (DataClass.Configuration, "chaves de assinatura do Embedded: identificador público e segredo CIFRADO (AES-GCM); revogação e rotação por procedimento próprio"),
        ["tenancy.organizations"] = (DataClass.Configuration, "organizações"),
        ["tenancy.business_units"] = (DataClass.Configuration, "unidades"),
        ["tenancy.departments"] = (DataClass.Configuration, "setores"),
        ["tenancy.department_coverages"] = (DataClass.Configuration, "estruturas atendidas por um setor compartilhado (Etapa 06, ADR 0044): só identificadores internos"),
        ["tenancy.department_service_epochs"] = (DataClass.Configuration, "cortes de atendimento por contexto de um setor (R4-05, ADR 0044 §15): só identificadores internos e o instante em que o contexto passou a ser atendido"),
        ["tenancy.structure_changes"] = (DataClass.Personal, "registro das mudanças administrativas da estrutura (Etapa 06): situação anterior e posterior, motivo e o usuário responsável; sem dado de cliente; somente relatório"),
        ["identity.user_structure_links"] = (DataClass.Personal, "vínculos dos colaboradores com unidades e setores (Etapa 06): só identificadores"),
        ["identity.structure_mappings"] = (DataClass.Configuration, "mapeamento de códigos externos para a estrutura interna por conexão do Embedded (Etapa 06, ADR 0044): código de texto e identificadores internos; nenhum segredo"),
        ["channels.channel_accounts"] = (DataClass.Configuration, "contas de canal"),
        ["channels.channel_instances"] = (DataClass.Configuration, "números/instâncias"),
        ["channels.channel_instance_units"] = (DataClass.Configuration, "unidades autorizadas por instância"),
        ["channels.channel_routes"] = (DataClass.Configuration, "rotas do canal"),
        ["channels.channel_secrets"] = (DataClass.Configuration, "credenciais cifradas (não são dado pessoal)"),
        ["channels.channel_webhooks"] = (DataClass.Configuration, "identificador opaco do webhook"),
        ["channels.channel_templates"] = (DataClass.Configuration, "modelos de mensagem aprovados na Meta (texto e estrutura de parâmetros; os valores preenchidos ficam na mensagem, não aqui)"),
        ["channels.account_send_state"] = (DataClass.Configuration, "estado de envio da conta"),
        ["contact_center.service_queues"] = (DataClass.Configuration, "filas"),
        ["contact_center.routing_rules"] = (DataClass.Configuration, "regras de roteamento"),
        ["contact_center.queue_memberships"] = (DataClass.Configuration, "atendentes por fila"),
        ["contact_center.queue_schedule_windows"] = (DataClass.Configuration, "horários das filas"),
        ["contact_center.queue_closures"] = (DataClass.Configuration, "fechamentos das filas"),
        ["agents.agent_definition_versions"] = (DataClass.Configuration, "versões da definição do agente"),
        ["agents.semantic_answer_settings"] = (DataClass.Configuration, "modo e limiares da resposta por similaridade de cada empresa (ADR 0034)"),
        ["workflows.workflow_versions"] = (DataClass.Configuration, "versões dos fluxos do chatbot visual (ADR 0037): o grafo (texto e desenho do fluxo), sem dado de cliente; a versão publicada é imutável"),
        ["workflows.flow_activations"] = (DataClass.Configuration, "ativações dos fluxos (ADR 0038): onde cada fluxo publicado atende, a parcela e a política de falha"),
        ["knowledge.semantic_texts"] = (DataClass.Configuration, "índice vetorial do conhecimento APROVADO (ADR 0034): texto de pergunta e alias publicados e seus vetores, nunca texto de cliente; derivado e reconstruível pela próxima publicação; só existe com o modo semântico ligado"),
        ["ai_gateway.ai_credentials"] = (DataClass.Configuration, "chaves de IA do tenant, cifradas"),
        ["ai_gateway.ai_tenant_settings"] = (DataClass.Configuration, "configuração de IA do tenant"),
        ["ai_gateway.usage_windows"] = (DataClass.Configuration, "janelas de consumo (limites)"),

        // Controle do banco
        ["agents.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["workflows.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["capabilities.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["capabilities.integration_connections"] = (DataClass.Configuration, "conexões do Motor de Integração (ADR 0035): endereço, autenticação e segredo CIFRADO (não é dado pessoal); sai com o encerramento da empresa"),
        ["capabilities.capability_definitions"] = (DataClass.Configuration, "operações versionadas do catálogo de integração (ADR 0035): molde da chamada, sem credencial nem dado de cliente"),
        ["capabilities.capability_executions"] = (DataClass.Personal, "registro das execuções de integração (ADR 0035): quem pediu, origem, atendimento correlacionado, versão e resultado; NUNCA parâmetros nem resposta (só uma escrita pendente guarda parâmetros cifrados, apagados ao concluir)"),
        ["knowledge.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations (só existe com o modo semântico ligado)"),
        ["ai_gateway.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["audit.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["channels.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["contact_center.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["conversations.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["identity.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
        ["tenancy.__ef_migrations_history"] = (DataClass.Infrastructure, "histórico de migrations"),
    };

    public static string Describe(DataClass classe) => classe switch
    {
        DataClass.Technical => "técnica (expurgo por política)",
        DataClass.Personal => "PESSOAL (só relatório)",
        DataClass.LegalRecord => "REFERÊNCIA (só relatório)",
        DataClass.Configuration => "configuração",
        _ => "controle do banco",
    };
}
