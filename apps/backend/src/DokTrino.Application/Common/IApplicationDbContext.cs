using DokTrino.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DokTrino.Application.Common;

/// <summary>
/// Abstraccion del DbContext para los casos de uso de Application, sin acoplar a la
/// implementacion concreta de Infrastructure. Expone solo los conjuntos que la capa necesita.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<PlatformUser> PlatformUsers { get; }
    DbSet<TenantUser> TenantUsers { get; }
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantConfiguration> TenantConfigurations { get; }
    DbSet<TenantEvolutionConfig> TenantEvolutionConfigs { get; }
    DbSet<WhatsAppLine> WhatsAppLines { get; }
    DbSet<WhatsAppLineBinding> WhatsAppLineBindings { get; }
    DbSet<PipelineStage> PipelineStages { get; }
    DbSet<PipelineFieldDefinition> PipelineFieldDefinitions { get; }
    DbSet<Lead> Leads { get; }
    DbSet<LeadActivity> LeadActivities { get; }
    DbSet<LeadNote> LeadNotes { get; }
    DbSet<LeadFile> LeadFiles { get; }
    DbSet<FollowUpTask> FollowUpTasks { get; }
    DbSet<Conversation> Conversations { get; }
    DbSet<Message> Messages { get; }
    DbSet<MessageTemplate> MessageTemplates { get; }
    DbSet<QuoteTemplate> QuoteTemplates { get; }
    DbSet<TemplateAsset> TemplateAssets { get; }
    DbSet<AiAgent> AiAgents { get; }
    DbSet<AiAgentResource> AiAgentResources { get; }
    DbSet<AiAgentPrompt> AiAgentPrompts { get; }
    DbSet<AiUsageLog> AiUsageLogs { get; }
    DbSet<AutomationRule> AutomationRules { get; }
    DbSet<FormDefinition> FormDefinitions { get; }
    DbSet<FormDefinitionSnapshot> FormDefinitionSnapshots { get; }
    DbSet<TipoProfesional> TiposProfesional { get; }
    DbSet<SubCategoriaProfesional> SubCategoriasProfesional { get; }
    DbSet<Profesional> Profesionales { get; }
    DbSet<ProfesionalSubCategoria> ProfesionalSubCategorias { get; }
    DbSet<ProfesionalAgencia> ProfesionalAgencias { get; }
    DbSet<Rol> Roles { get; }
    DbSet<RolPermiso> RolPermisos { get; }
    DbSet<Sucursal> Sucursales { get; }
    DbSet<TenantUserSucursal> TenantUserSucursales { get; }
    DbSet<RelacionFormulario> RelacionesFormulario { get; }
    DbSet<TipologiaArchivo> TipologiaArchivos { get; }
    DbSet<Pais> Paises { get; }
    DbSet<Departamento> Departamentos { get; }
    DbSet<Municipio> Municipios { get; }
    DbSet<Segmento> Segmentos { get; }
    DbSet<ModuloTenant> ModulosTenant { get; }
    DbSet<TablaRetencionDocumental> TablasRetencionDocumental { get; }
    DbSet<Dependencia> Dependencias { get; }
    DbSet<Serie> Series { get; }
    DbSet<Subserie> Subseries { get; }
    DbSet<TipologiaDocumental> TipologiasDocumentales { get; }
    DbSet<TokenDependencia> TokensDependencia { get; }
    DbSet<RespuestaTablaDocumental> RespuestasTablaDocumental { get; }
    DbSet<FormatoSerie> FormatosSerie { get; }
    DbSet<CargoSerie> CargosSerie { get; }
    DbSet<FuncionarioCargo> FuncionariosCargo { get; }
    DbSet<DirectorioSerie> DirectoriosSerie { get; }
    DbSet<Expediente> Expedientes { get; }
    DbSet<CuestionarioCapacitacion> Cuestionarios { get; }
    DbSet<CuestionarioPregunta> CuestionarioPreguntas { get; }
    DbSet<CuestionarioIntento> CuestionarioIntentos { get; }
    DbSet<Curso> Cursos { get; }
    DbSet<CursoModulo> CursoModulos { get; }
    DbSet<CursoLeccion> CursoLecciones { get; }
    DbSet<CursoProgreso> CursoProgresos { get; }
    DbSet<ConfiguracionCursoCliente> ConfiguracionesCursoCliente { get; }
    DbSet<ProcesoNodo> ProcesoNodos { get; }
    DbSet<ProcesoTransicion> ProcesoTransiciones { get; }
    DbSet<NivelTopografico> NivelesTopograficos { get; }
    DbSet<ElementoTopografico> ElementosTopograficos { get; }
    DbSet<Complemento> Complementos { get; }
    DbSet<CatalogoCaracteristica> CatalogoCaracteristicas { get; }
    DbSet<ColaboradorDependencia> ColaboradoresDependencia { get; }
    DbSet<FormacionDependencia> FormacionesDependencia { get; }
    DbSet<TrazaRevisionDependencia> TrazasRevisionDependencia { get; }
    DbSet<ArchivoCargaDependencia> ArchivosCargaDependencia { get; }
    DbSet<TrazaEliminacionRespuesta> TrazasEliminacionRespuesta { get; }
    DbSet<Cerebro> Cerebros { get; }
    DbSet<CategoriaCerebro> CategoriasCerebro { get; }
    DbSet<NotaCerebro> NotasCerebro { get; }
    DbSet<ConversacionAgente> ConversacionesAgente { get; }
    DbSet<MensajeConversacion> MensajesConversacion { get; }
    DbSet<CerebroPlantilla> CerebrosPlantilla { get; }
    DbSet<NotaCerebroPlantilla> NotasCerebroPlantilla { get; }
    DbSet<TrazaCatalogo> TrazasCatalogo { get; }
    DbSet<Radicado> Radicados { get; }
    DbSet<Bodega> Bodegas { get; }
    DbSet<Caja> Cajas { get; }
    DbSet<Carpeta> Carpetas { get; }
    DbSet<ArchivoDigital> ArchivosDigitales { get; }
    DbSet<CarpetaArchivo> CarpetasArchivo { get; }
    DbSet<Tag> Tags { get; }
    DbSet<ArchivoTag> ArchivoTags { get; }
    DbSet<AprobacionDocumento> AprobacionesDocumento { get; }
    DbSet<ProcesoDefinicion> ProcesosDefinicion { get; }
    DbSet<ProcesoActividad> ProcesoActividades { get; }
    DbSet<ProcesoInstancia> ProcesoInstancias { get; }
    DbSet<Tarea> Tareas { get; }
    DbSet<BiServicio> BiServicios { get; }
    DbSet<BiTokenUso> BiTokensUso { get; }
    DbSet<BiLog> BiLogs { get; }
    DbSet<SaasPlan> SaasPlans { get; }
    DbSet<SaasPlanLimit> SaasPlanLimits { get; }
    DbSet<TenantSubscription> TenantSubscriptions { get; }
    DbSet<TenantPayment> TenantPayments { get; }
    DbSet<WompiMasterConfig> WompiMasterConfigs { get; }
    DbSet<WompiWebhookEvent> WompiWebhookEvents { get; }
    DbSet<EvolutionMasterConfig> EvolutionMasterConfigs { get; }
    DbSet<AiProviderConfig> AiProviderConfigs { get; }
    DbSet<PlatformBranding> PlatformBrandings { get; }
    DbSet<EmailConfig> EmailConfigs { get; }
    DbSet<GoogleAuthConfig> GoogleAuthConfigs { get; }
    DbSet<TenantApiConfig> TenantApiConfigs { get; }
    DbSet<PasswordResetToken> PasswordResetTokens { get; }
    DbSet<SuperAdminAuditLog> SuperAdminAuditLogs { get; }
    DbSet<SqlConsoleLog> SqlConsoleLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
