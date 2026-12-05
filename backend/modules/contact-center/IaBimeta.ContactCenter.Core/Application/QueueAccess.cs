using IaBimeta.ContactCenter.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.ContactCenter.Application;

/// <summary>
/// O que o usuário pode fazer com os itens de UMA fila. O acesso vem de três fontes explícitas e nenhuma se soma às outras sem
/// querer: a permissão por organização (<see cref="Permission.QueueManage"/> e <see cref="Permission.QueueRead"/>), o papel na
/// fila (atendente ou supervisor) e o fato de ser o responsável pela conversa. Estar em uma fila não dá acesso a nenhuma outra
/// fila, unidade ou conversa do tenant, e o contexto de sistema (o worker, o Agents) passa por todas as portas.
/// </summary>
internal sealed record QueueAccess(RequestContext Context, ServiceQueue Queue, QueueMemberRole? Role, bool GrantedCustomerSession = false, bool HasQueueRestrictions = true)
{
    /// <summary>
    /// H06-FUN-01: supervisão de LEITURA do conteúdo pela organização, sem papel nesta fila. Exige as DUAS permissões (<see cref="Permission.QueueSupervise"/> e <see cref="Permission.QueueRead"/>) na organização da fila e a AUSÊNCIA de restrição por fila:
    /// quem participa de alguma fila da organização fica restrito às filas dele (a restrição explícita prevalece). <see cref="HasQueueRestrictions"/> nasce VERDADEIRO: sem a verificação positiva da ausência de participações (falha de carga, contexto de
    /// outro tipo), não há supervisão. Nunca abre escrita nem gestão: <see cref="CanWork(Guid?)"/> e <see cref="IsManager"/> não mudam.
    /// </summary>
    public bool OrganizationSupervision =>
        !Outside && !HasQueueRestrictions && Context.IsAllowed(Permission.QueueSupervise, Queue.OrganizationId) && Context.IsAllowed(Permission.QueueRead, Queue.OrganizationId);

    /// <summary>
    /// SÓ de leitura, e SÓ no modo <c>CustomerOnly</c> (ADR 0041, D5): a sessão do item é de um contato com vínculo ATIVO para um cliente autorizado na sessão embutida, verificado agora pelo Conversations. Nessas condições o item
    /// aparece e o conteúdo pode ser lido, na organização da conexão, mesmo sem papel na fila; nada aqui abre escrita (<see cref="Outside"/> continua fechando <see cref="CanWork(QueueItem)"/>, gestão e participação).
    /// </summary>
    private bool CustomerRead(QueueItem item) =>
        GrantedCustomerSession && Context.Principal?.Embedded is { CustomerOnly: true } escopo && item.OrganizationId == escopo.OrganizationId && Queue.OrganizationId == escopo.OrganizationId
        && Within(item); // E06-01: a autorização por cliente NUNCA amplia a abrangência estrutural (unidade e setor) do usuário

    public Guid? UserId => Context.Principal?.UserId;

    /// <summary>A sessão embutida (ADR 0039) só alcança filas da organização da conexão, e a de modo CustomerOnly nenhuma: fora do limite, nenhuma via de acesso vale (grupo, participação nem responsável).</summary>
    public bool Outside => Context.IsOutsideEmbeddedScope(Queue.OrganizationId);

    public bool IsMember => !Outside && Role is not null;

    /// <summary>Gere as filas da organização (ou é o contexto de sistema).</summary>
    public bool IsManager => !Outside && Context.IsAllowed(Permission.QueueManage, Queue.OrganizationId);

    /// <summary>Supervisiona a fila: quem a gere, ou o supervisor dela.</summary>
    public bool IsSupervisor => IsManager || Role == QueueMemberRole.Supervisor;

    /// <summary>Lê as filas da organização (visão de todos os itens, sem operar).</summary>
    public bool IsOrganizationReader => !Outside && Context.IsAllowed(Permission.QueueRead, Queue.OrganizationId);

    /// <summary>
    /// O item aparece para o usuário? Quem está na fila (atendente ou supervisor), quem gere as filas da organização e quem as lê
    /// veem a situação dos itens dela (quem é o responsável, em que estado está). O que não aparece responde como inexistente
    /// (TEN-2): uma fila de que o usuário não participa e que ele não lê não existe para ele. O conteúdo da conversa tem regra
    /// própria (<see cref="CanReadConversation"/>).
    /// </summary>
    public bool CanSee(QueueItem item) => CustomerRead(item) || (CanSeeQueue && !Context.IsOutsideEmbeddedScope(item.OrganizationId) && Within(item));

    /// <summary>
    /// Etapa 06 (decisão 06): os vínculos do usuário com unidades e setores RESTRINGEM o acesso dentro da organização (interseção com a permissão e com o papel na fila). Sem vínculo na organização do item, vale a
    /// organização inteira; com vínculos, só a unidade ou o setor vinculado. Nunca amplia: é uma condição a mais.
    /// </summary>
    private bool Within(QueueItem item) => Context.IsWithinStructureLinks(item.OrganizationId, item.BusinessUnitId, item.DepartmentId);

    /// <summary>A leitura do conteúdo por cliente autorizado (<c>CustomerOnly</c>): vale para o item da sessão vinculada, em qualquer estado, e só leitura.</summary>
    public bool CanReadConversation(QueueItem item, QueueItemStatus status, Guid? assignedUserId) => CustomerRead(item) || (Within(item) && CanReadConversation(status, assignedUserId));

    /// <summary>
    /// A fila atende o lugar onde o item diz que a conversa está (organização, unidade e setor)? Quem lê o conteúdo por uma fila não pode ler
    /// uma conversa que, pelo próprio item, está fora do que a fila cobre.
    /// </summary>
    public bool Covers(QueueItem item) => Queue.Covers(item.OrganizationId, item.BusinessUnitId, item.DepartmentId);

    /// <summary>A fila (e os itens dela) aparece para o usuário: quem está nela, quem a gere e quem lê as filas da organização.</summary>
    public bool CanSeeQueue => IsSupervisor || IsOrganizationReader || IsMember;

    /// <summary>
    /// Opera sobre o atendimento (devolver à fila, transferir, passar para outro atendente, devolver à IA): o responsável pela
    /// conversa ou quem a supervisiona. Um atendente comum não mexe na conversa de outro.
    /// </summary>
    public bool CanWork(QueueItem item) => !Context.IsOutsideEmbeddedScope(item.OrganizationId) && Within(item) && CanWork(item.AssignedUserId);

    /// <summary>
    /// A mesma regra de <see cref="CanWork(QueueItem)"/> sobre o responsável EFETIVO, o que o Conversations tem a autoridade de dizer
    /// (BOUNDARIES.md §6), e não o que a projeção local do item ainda mostra. As operações que mudam o atendimento autorizam sobre este
    /// responsável e, além disso, sobre o do item: onde os dois divergem, quem só é responsável por um deles não opera.
    /// </summary>
    public bool CanWork(Guid? responderUserId) => !Outside && (IsSupervisor || (UserId is not null && responderUserId == UserId));

    /// <summary>
    /// Lê o conteúdo da conversa: o responsável, o supervisor, ou um atendente da fila enquanto a conversa espera (que poderia
    /// assumi-la de qualquer modo). Quem só lê as filas da organização não lê o conteúdo por aqui.
    /// </summary>
    public bool CanReadConversation(QueueItem item) => !Context.IsOutsideEmbeddedScope(item.OrganizationId) && Within(item) && CanReadConversation(item.Status, item.AssignedUserId);

    /// <summary>
    /// A mesma regra de <see cref="CanReadConversation(QueueItem)"/> sobre um estado de atendimento que NÃO é o gravado no item: quem a
    /// leitura da conversa consulta é o responsável efetivo, que o Conversations tem a autoridade de dizer (BOUNDARIES.md §6), e não o que a
    /// projeção local ainda mostra.
    /// </summary>
    public bool CanReadConversation(QueueItemStatus status, Guid? assignedUserId) =>
        !Outside && (IsSupervisor
        || OrganizationSupervision
        || (UserId is not null && assignedUserId == UserId)
        || (IsMember && status == QueueItemStatus.Waiting));
}
