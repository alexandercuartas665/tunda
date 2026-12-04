using DokTrino.Application.Admin;
using DokTrino.Application.Auth;
using DokTrino.Application.Common;
using Microsoft.Extensions.DependencyInjection;

namespace DokTrino.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<ITenantAdminService, TenantAdminService>();
        services.AddScoped<IPlanAdminService, PlanAdminService>();
        services.AddScoped<ISubscriptionAdminService, SubscriptionAdminService>();
        services.AddScoped<IPaymentAdminService, PaymentAdminService>();
        services.AddScoped<IPaymentReceiptService, PaymentReceiptService>();
        services.AddScoped<IAuditAdminService, AuditAdminService>();
        services.AddScoped<IWompiConfigService, WompiConfigService>();
        services.AddScoped<IEvolutionMasterConfigService, EvolutionMasterConfigService>();
        services.AddScoped<IAiServerConfigService, AiServerConfigService>();
        services.AddScoped<IWompiWebhookService, WompiWebhookService>();
        services.AddScoped<IWompiCheckoutService, WompiCheckoutService>();
        services.AddScoped<IRecurringBillingService, RecurringBillingService>();
        services.AddScoped<IOnboardingService, OnboardingService>();
        services.AddScoped<ISelfSignupService, SelfSignupService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IGoogleSignInService, GoogleSignInService>();
        services.AddScoped<IPlatformBrandingService, PlatformBrandingService>();
        services.AddScoped<IModuloMenuService, ModuloMenuService>();
        services.AddScoped<Tenancy.IImportacionEntreEmpresasService, Tenancy.ImportacionEntreEmpresasService>();
        services.AddScoped<IEmailConfigService, EmailConfigService>();
        services.AddScoped<IGoogleAuthConfigService, GoogleAuthConfigService>();
        services.AddScoped<Tenancy.ITenantUserService, Tenancy.TenantUserService>();
        services.AddScoped<Tenancy.IAdvisorService, Tenancy.AdvisorService>();
        services.AddScoped<Tenancy.IEvolutionConfigService, Tenancy.EvolutionConfigService>();
        services.AddScoped<Tenancy.IWhatsAppLineService, Tenancy.WhatsAppLineService>();
        services.AddScoped<Tenancy.IWhatsAppConnectorService, Tenancy.WhatsAppConnectorService>();
        services.AddScoped<Tenancy.IPipelineService, Tenancy.PipelineService>();
        services.AddScoped<Tenancy.ILeadService, Tenancy.LeadService>();
        services.AddScoped<Tenancy.ITenantApiService, Tenancy.TenantApiService>();
        services.AddScoped<Tenancy.IFollowUpTaskService, Tenancy.FollowUpTaskService>();
        services.AddScoped<Tenancy.IChatService, Tenancy.ChatService>();
        services.AddScoped<Tenancy.IMessageTemplateService, Tenancy.MessageTemplateService>();
        services.AddScoped<Tenancy.ITipologiaArchivoService, Tenancy.TipologiaArchivoService>();
        services.AddScoped<Tenancy.IQuoteTemplateService, Tenancy.QuoteTemplateService>();
        services.AddScoped<Tenancy.ITemplateAssetService, Tenancy.TemplateAssetService>();
        services.AddScoped<Tenancy.IQuoteRenderService, Tenancy.QuoteRenderService>();
        // Broadcaster por defecto (no-op); la app host con SignalR lo reemplaza.
        services.AddScoped<Tenancy.IChatBroadcaster, Tenancy.NoOpChatBroadcaster>();
        services.AddScoped<Tenancy.IWebhookAdminService, Tenancy.WebhookAdminService>();
        // Tunel por defecto (no-op); la app host con cloudflared lo reemplaza por singleton.
        services.AddSingleton<Tenancy.IDevTunnel, Tenancy.NoOpDevTunnel>();
        services.AddScoped<Tenancy.IChatIngestService, Tenancy.ChatIngestService>();
        services.AddScoped<Tenancy.IDashboardService, Tenancy.DashboardService>();
        services.AddScoped<Tenancy.IAiAgentService, Tenancy.AiAgentService>();
        services.AddScoped<Tenancy.IAiUsageService, Tenancy.AiUsageService>();
        services.AddScoped<Tenancy.IAiInferenceService, Tenancy.AiInferenceService>();
        // Herramientas de agente (function calling). La TRD se expone en SOLO LECTURA.
        services.AddScoped<Tenancy.IAgentToolset, Tenancy.TrdLecturaToolset>();
        services.AddScoped<Tenancy.IAgentToolset, Tenancy.CerebroToolset>();
        services.AddScoped<Tenancy.IAutomationService, Tenancy.AutomationService>();
        services.AddScoped<Tenancy.IFormDefinitionService, Tenancy.FormDefinitionService>();
        services.AddScoped<Tenancy.IFormDefinitionVersionService, Tenancy.FormDefinitionVersionService>();
        services.AddScoped<Tenancy.IProfesionalConfigService, Tenancy.ProfesionalConfigService>();
        services.AddScoped<Tenancy.IRolService, Tenancy.RolService>();
        services.AddScoped<Tenancy.ISucursalService, Tenancy.SucursalService>();
        services.AddScoped<Tenancy.IUsuarioAdminService, Tenancy.UsuarioAdminService>();
        services.AddScoped<Tenancy.IEmpresaSelectorService, Tenancy.EmpresaSelectorService>();
        services.AddScoped<Tenancy.ISedeSelectorService, Tenancy.SedeSelectorService>();
        services.AddScoped<Tenancy.ISedeCatalogoPublicoService, Tenancy.SedeCatalogoPublicoService>();
        services.AddScoped<Tenancy.IGeografiaService, Tenancy.GeografiaService>();
        services.AddScoped<Tenancy.IRelacionFormularioService, Tenancy.RelacionFormularioService>();
        services.AddScoped<Tenancy.ITrdAdminService, Tenancy.TrdAdminService>();
        services.AddScoped<Tenancy.ICerebroService, Tenancy.CerebroService>();
        services.AddScoped<Tenancy.IAgenteCerebrosService, Tenancy.AgenteCerebrosService>();
        services.AddScoped<Tenancy.IConversacionAgenteService, Tenancy.ConversacionAgenteService>();
        services.AddScoped<Admin.ICerebroPlantillaService, Admin.CerebroPlantillaService>();
        services.AddScoped<Admin.ICerebroPlantillaPublicador, Admin.CerebroPlantillaPublicador>();
        services.AddScoped<Tenancy.ITrdClienteService, Tenancy.TrdClienteService>();
        services.AddScoped<Tenancy.IRadicacionService, Tenancy.RadicacionService>();
        services.AddScoped<Tenancy.IArchivoFisicoService, Tenancy.ArchivoFisicoService>();
        services.AddScoped<Tenancy.IArchivoDigitalService, Tenancy.ArchivoDigitalService>();
        services.AddScoped<Tenancy.IDashboardDocumentalService, Tenancy.DashboardDocumentalService>();
        services.AddScoped<Tenancy.IBusquedaGlobalService, Tenancy.BusquedaGlobalService>();
        services.AddScoped<Trd.ITrdExcelExporter, Trd.TrdExcelExporter>();
        services.AddScoped<Trd.IAgendaExcelExporter, Trd.AgendaExcelExporter>();
        services.AddScoped<Trd.IUsuariosExcelExporter, Trd.UsuariosExcelExporter>();
        services.AddScoped<Tenancy.IIndicadoresService, Tenancy.IndicadoresService>();
        services.AddScoped<Trd.IIndicadoresExcelExporter, Trd.IndicadoresExcelExporter>();
        services.AddScoped<Tenancy.IConfiguracionDocumentalService, Tenancy.ConfiguracionDocumentalService>();
        services.AddScoped<Tenancy.ICatalogoPapeleraService, Tenancy.CatalogoPapeleraService>();
        services.AddScoped<Tenancy.IEditorSeriesService, Tenancy.EditorSeriesService>();
        services.AddScoped<Tenancy.IImportadorBancoAgnService, Tenancy.ImportadorBancoAgnService>();
        services.AddScoped<Tenancy.ICursoService, Tenancy.CursoService>();
        services.AddScoped<Tenancy.IClienteCursoService, Tenancy.ClienteCursoService>();
        services.AddScoped<Tenancy.IExpedienteService, Tenancy.ExpedienteService>();
        services.AddScoped<Tenancy.ITopografiaService, Tenancy.TopografiaService>();
        services.AddScoped<Bpmn.IBpmnEngine, Bpmn.BpmnEngine>();
        services.AddScoped<Tenancy.ICuestionarioService, Tenancy.CuestionarioService>();
        services.AddScoped<Tenancy.IRetencionAlertaService, Tenancy.RetencionAlertaService>();
        services.AddScoped<Tenancy.IBpmnService, Tenancy.BpmnService>();
        services.AddScoped<Tenancy.IClasificadorTrdService, Tenancy.ClasificadorTrdService>();
        services.AddScoped<Tenancy.IBiServicioAdminService, Tenancy.BiServicioAdminService>();
        services.AddScoped<Tenancy.ITenantBrandingPublicoService, Tenancy.TenantBrandingPublicoService>();
        return services;
    }
}
