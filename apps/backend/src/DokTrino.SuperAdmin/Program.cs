using System.Globalization;
using System.Security.Claims;
using DokTrino.Application;
using DokTrino.Application.Common;
using DokTrino.Application.Common.Auth;
using DokTrino.Domain.Entities;
using DokTrino.Domain.Enums;
using DokTrino.Infrastructure;
using DokTrino.Infrastructure.Persistence;
using DokTrino.SuperAdmin.Auth;
using DokTrino.SuperAdmin.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Formato numerico uniforme en todo el sistema, independiente del locale del servidor (dev o Railway):
// coma = separador de miles, punto = decimal (ej. 3,500,000.50). Evita que el host cambie como se ven los montos.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    // Sube el limite de mensajes del circuito SignalR: al arrastrar y soltar archivos al chat,
    // el contenido viaja como base64 por invokeMethodAsync y el limite por defecto (32 KB) lo
    // rechazaba en silencio. 32 MB cubre el tope de 16 MB del archivo (~21 MB en base64).
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 32L * 1024 * 1024);

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
// JWT para la Admin Agent API (Capa 6) re-hospedada en este host. Coexiste con la cookie del
// Blazor: la cookie es el esquema por defecto (UI); el bearer valida /connect/token y /admin/...
var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
if (string.IsNullOrWhiteSpace(jwtSettings.SigningKey))
{
    if (builder.Environment.IsDevelopment())
    {
        jwtSettings.SigningKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
    }
    else
    {
        throw new InvalidOperationException("Jwt:SigningKey es obligatorio fuera de Development (Admin Agent API).");
    }
}
builder.Services.Configure<JwtSettings>(o =>
{
    o.Issuer = jwtSettings.Issuer;
    o.Audience = jwtSettings.Audience;
    o.SigningKey = jwtSettings.SigningKey;
    o.AccessTokenMinutes = jwtSettings.AccessTokenMinutes;
});
System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwtSettings.SigningKey)),
            NameClaimType = "sub"
        };
    });
builder.Services.AddAuthorizationBuilder()
    // Operador de plataforma (Super Admin / roles internos): tiene claim platform_role.
    .AddPolicy("PlatformOperator", p => p.RequireClaim("platform_role"))
    // Miembro de una agencia: tiene claim tenant_id.
    .AddPolicy("TenantMember", p => p.RequireClaim("tenant_id"))
    // Admin Agent API: super admin autenticado por JWT bearer (NO por la cookie del Blazor).
    .AddPolicy("SuperAdminOnly", p => p
        .AddAuthenticationSchemes(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
        .RequireClaim("platform_role", nameof(PlatformRole.SuperAdmin)));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();
// CookieUserContext sirve como ITenantContext (cookie del Blazor) y ITenantImpersonation (override
// cross-tenant de la Admin Agent API); el mismo scoped para que el override afecte al DbContext.
builder.Services.AddScoped<CookieUserContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<CookieUserContext>());
builder.Services.AddScoped<ITenantImpersonation>(sp => sp.GetRequiredService<CookieUserContext>());
builder.Services.AddScoped<DokTrino.Application.Tenancy.IAdminAgentService, DokTrino.Application.Tenancy.AdminAgentService>();

// Chat en tiempo real (SignalR): reemplaza el broadcaster no-op por el real.
builder.Services.AddSignalR();
builder.Services.AddScoped<DokTrino.Application.Tenancy.IChatBroadcaster, DokTrino.SuperAdmin.RealTime.SignalRChatBroadcaster>();
// Tunel de desarrollo real (cloudflared); reemplaza el no-op de Application.
builder.Services.AddSingleton<DokTrino.Application.Tenancy.IDevTunnel, DokTrino.SuperAdmin.RealTime.CloudflaredTunnel>();
// Storage de archivos servibles (wwwroot/uploads) para que servicios de Application
// puedan persistir binarios (ej. firmas remotas) sin acoplarse a IWebHostEnvironment.
builder.Services.AddSingleton<DokTrino.Application.Common.IUploadStorage, DokTrino.SuperAdmin.RealTime.WwwRootUploadStorage>();

var app = builder.Build();

// Detras del proxy de Railway (TLS en el borde, HTTP al contenedor): leer
// X-Forwarded-Proto/For para que Request.Scheme sea "https". Asi las cookies
// seguras del login y UseHttpsRedirection funcionan sin bucles de redireccion.
// Debe ir lo antes posible en el pipeline.
var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedOptions.KnownNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();

    // En produccion las migraciones NO se aplican solas. Si DOKTRINO_RUN_MIGRATIONS=true
    // (variable de Railway), aplicar las migraciones pendientes al arrancar. Es seguro
    // con una sola instancia web; el seed de demo no corre en produccion.
    if (string.Equals(Environment.GetEnvironmentVariable("DOKTRINO_RUN_MIGRATIONS"), "true", StringComparison.OrdinalIgnoreCase))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DokTrinoDbContext>();
        await db.Database.MigrateAsync();

        // Bootstrap del super admin en produccion, bajo flag EXPLICITO. SeedAsync
        // solo crea si la base esta vacia (idempotente), asi que dejar el flag
        // encendido no reinyecta ni pisa datos. Sin esto la base de prod queda sin
        // ninguna cuenta y no hay como entrar. No corre el seed pesado de demo
        // (usuarios homecare, geografia): solo super admin + agencia demo + roles.
        if (string.Equals(Environment.GetEnvironmentVariable("DOKTRINO_RUN_SEED"), "true", StringComparison.OrdinalIgnoreCase))
        {
            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            await seeder.SeedAsync();
            await seeder.EnsureAdministradorRolAsync();
        }
    }
}
else
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<DokTrinoDbContext>();
    await db.Database.MigrateAsync();
    var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
    await seeder.SeedAsync();
    await seeder.EnsureDemoTemplateAssetsAsync();
    await seeder.EnsureAdministradorRolAsync();
    await seeder.EnsureSedesDokTrinoAsync();
    await seeder.EnsureDokTrinoRealUsersAsync();
    await seeder.EnsureComplementosAgnAsync();

    // Geografia (Pais/Departamento/Municipio) via api-colombia.com. Idempotente.
    // Si la API esta caida, solo registra warning y sigue.
    var geoSeeder = scope.ServiceProvider.GetRequiredService<DokTrino.Infrastructure.Geo.ApiColombiaSeeder>();
    await geoSeeder.EnsureColombiaAsync();
}

app.UseHttpsRedirection();
// Sirve archivos subidos en tiempo de ejecucion (logos de agencias en wwwroot/uploads).
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

// Admin Agent API (Capa 6): login JWT + endpoints cross-tenant, servidos por este host (el que se despliega).
app.MapAgentAdminApi();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapHub<DokTrino.SuperAdmin.RealTime.ChatHub>("/hubs/chat");

app.MapPost("/auth/login", async (
    HttpContext http,
    [FromForm] string usuario,
    [FromForm] string password,
    [FromForm] string? sede,
    IApplicationDbContext db,
    IPasswordHasher hasher) =>
{
    // Aceptar email o documento (cedula). Si trae '@' lo tratamos como correo.
    var raw = (usuario ?? string.Empty).Trim();
    var lower = raw.ToLowerInvariant();
    PlatformUser? user;
    if (raw.Contains('@'))
    {
        user = await db.PlatformUsers.FirstOrDefaultAsync(u => u.Email == lower);
    }
    else
    {
        user = await db.PlatformUsers.FirstOrDefaultAsync(u => u.Documento == raw);
    }

    if (user is null
        || user.Status != PlatformUserStatus.Active
        || string.IsNullOrEmpty(user.PasswordHash)
        || !hasher.Verify(user.PasswordHash, password ?? string.Empty))
    {
        return Results.Redirect("/login?error=1");
    }

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.DisplayName ?? user.Email),
        new(ClaimTypes.Email, user.Email)
    };

    // Super Admin: ignora la sede seleccionada y va al panel SaaS.
    if (user.PlatformRole is PlatformRole role)
    {
        claims.Add(new Claim("platform_role", role.ToString()));
        var idSuper = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(idSuper));
        return Results.Redirect("/");
    }

    // Memberships del usuario.
    var memberships = await db.TenantUsers.IgnoreQueryFilters()
        .Where(tu => tu.PlatformUserId == user.Id && tu.Status == PlatformUserStatus.Active)
        .OrderBy(tu => tu.CreatedAt)
        .ToListAsync();

    var sedeStr = (sede ?? "").Trim();

    // GLOBAL: solo permitido para usuarios marcados globales. Entra sin sede pero con tenant_id.
    if (string.Equals(sedeStr, "GLOBAL", StringComparison.OrdinalIgnoreCase))
    {
        if (!user.EsGlobal) { return Results.Redirect("/login?error=2"); }
        Guid tenantId;
        TenantRole rol = TenantRole.Owner;
        if (memberships.Count > 0)
        {
            tenantId = memberships[0].TenantId;
            rol = memberships[0].TenantRole;
        }
        else
        {
            // Sin membresia: tomar el primer tenant activo del SaaS.
            var first = await db.Tenants.IgnoreQueryFilters()
                .Where(t => t.Status == TenantStatus.Active || t.Status == TenantStatus.Trial)
                .OrderBy(t => t.Name)
                .FirstOrDefaultAsync();
            if (first is null) { return Results.Redirect("/login?error=3"); }
            tenantId = first.Id;
        }
        claims.Add(new Claim("tenant_id", tenantId.ToString()));
        claims.Add(new Claim("tenant_role", rol.ToString()));
        claims.Add(new Claim("global_access", "1"));
        // NOTA: No agregamos profesional_id en el flujo global. Ese claim
        // tiene un side-effect (NavMenu lo interpreta como "perfil de campo"
        // y oculta el resto de los modulos). Para firmas se resuelve via
        // FirmaResolverService.ResolverFirmaProfesionalPorPlatformUserAsync
        // a partir del NameIdentifier (platform_user_id) + tenant_id.
        var idGlobal = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(idGlobal));
        return Results.Redirect("/");
    }

    // Sede especifica: el usuario eligio en que sucursal trabajar.
    if (Guid.TryParse(sedeStr, out var sucursalId))
    {
        var suc = await db.Sucursales.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sucursalId && s.Activo);
        if (suc is null) { return Results.Redirect("/login?error=4"); }

        var membership = memberships.FirstOrDefault(m => m.TenantId == suc.TenantId);
        // Verificar que la sede este dentro de las asignadas al usuario, salvo que sea global.
        if (membership is null && !user.EsGlobal) { return Results.Redirect("/login?error=5"); }
        if (membership is not null)
        {
            var asignadas = await db.TenantUserSucursales.IgnoreQueryFilters()
                .Where(x => x.TenantUserId == membership.Id)
                .Select(x => x.SucursalId)
                .ToListAsync();
            if (asignadas.Count > 0 && !asignadas.Contains(sucursalId) && !user.EsGlobal)
            {
                return Results.Redirect("/login?error=6");
            }
        }

        claims.Add(new Claim("tenant_id", suc.TenantId.ToString()));
        claims.Add(new Claim("tenant_role", (membership?.TenantRole ?? TenantRole.Owner).ToString()));
        claims.Add(new Claim("sucursal_id", sucursalId.ToString()));
        if (user.EsGlobal) { claims.Add(new Claim("global_access", "1")); }
        // Si el TenantUser esta vinculado a un Profesional, el claim "profesional_id"
        // marca al usuario como perfil de campo (solo Atencion en el menu lateral).
        if (membership?.ProfesionalId is Guid pidSede)
        {
            claims.Add(new Claim("profesional_id", pidSede.ToString()));
        }
        var idSede = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(idSede));
        // Profesionales van directo a Atencion; el resto (admin/coordinador), a Admision
        // que es el punto de partida natural del flujo clinico.
        return Results.Redirect(membership?.ProfesionalId is not null ? "/" : "/");
    }

    // Sin sede valida: fallback al flujo anterior (compatibilidad).
    if (memberships.Count == 1 && !user.EsGlobal)
    {
        var m = memberships[0];
        claims.Add(new Claim("tenant_id", m.TenantId.ToString()));
        claims.Add(new Claim("tenant_role", m.TenantRole.ToString()));
        if (m.ProfesionalId is Guid pidFb) { claims.Add(new Claim("profesional_id", pidFb.ToString())); }
    }
    else
    {
        claims.Add(new Claim("needs_tenant", "1"));
        if (user.EsGlobal) { claims.Add(new Claim("is_global", "1")); }
    }
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect(memberships.Count == 1 && !user.EsGlobal ? "/" : "/seleccionar-empresa");
}).DisableAntiforgery();

// Selector de empresa: el usuario eligio un tenant tras el login. Validamos que pueda entrar
// (membership activo, o usuario global con tenant activo), enriquecemos el cookie con
// tenant_id + tenant_role y devolvemos al panel.
app.MapPost("/auth/select-empresa", async (
    HttpContext http,
    [FromForm] Guid tenantId,
    DokTrino.Application.Tenancy.IEmpresaSelectorService selector,
    DokTrino.Application.Tenancy.ISedeSelectorService sedes) =>
{
    if (http.User?.Identity?.IsAuthenticated != true)
    {
        return Results.Redirect("/login");
    }
    if (!Guid.TryParse(http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
    {
        return Results.Redirect("/login");
    }

    var resultado = await selector.ResolverAsync(userId, tenantId);
    if (resultado is null)
    {
        return Results.Redirect("/seleccionar-empresa?error=1");
    }

    // Reconstruir claims preservando identidad y agregando tenant_id + tenant_role.
    var keep = new List<Claim>();
    foreach (var c in http.User.Claims)
    {
        if (c.Type is "tenant_id" or "tenant_role" or "needs_tenant" or "sucursal_id") { continue; }
        keep.Add(c);
    }
    keep.Add(new Claim("tenant_id", resultado.TenantId.ToString()));
    keep.Add(new Claim("tenant_role", resultado.TenantRole));
    if (resultado.EsGlobalAccess) { keep.Add(new Claim("global_access", "1")); }

    // Si el usuario tiene exactamente una sede a su alcance, entrar directo con sucursal_id.
    // Si tiene varias o ninguna, dejarlo en el selector de sede (o seguir sin sede si no hay).
    var disponibles = await sedes.GetSedesAsync(userId, resultado.TenantId);
    string destino = "/";
    if (disponibles.Count == 1)
    {
        keep.Add(new Claim("sucursal_id", disponibles[0].Id.ToString()));
    }
    else if (disponibles.Count > 1)
    {
        keep.Add(new Claim("needs_sucursal", "1"));
        destino = "/seleccionar-sede";
    }

    var identity = new ClaimsIdentity(keep, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect(destino);
}).DisableAntiforgery();

// Selector de sede: el usuario eligio en que sucursal va a trabajar dentro del tenant activo.
app.MapPost("/auth/select-sede", async (
    HttpContext http,
    [FromForm] Guid sucursalId,
    DokTrino.Application.Tenancy.ISedeSelectorService sedes) =>
{
    if (http.User?.Identity?.IsAuthenticated != true)
    {
        return Results.Redirect("/login");
    }
    if (!Guid.TryParse(http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
    {
        return Results.Redirect("/login");
    }
    if (!Guid.TryParse(http.User.FindFirst("tenant_id")?.Value, out var tenantId))
    {
        return Results.Redirect("/seleccionar-empresa");
    }
    if (!await sedes.PuedeAccederAsync(userId, tenantId, sucursalId))
    {
        return Results.Redirect("/seleccionar-sede?error=1");
    }

    var keep = new List<Claim>();
    foreach (var c in http.User.Claims)
    {
        if (c.Type is "sucursal_id" or "needs_sucursal") { continue; }
        keep.Add(c);
    }
    keep.Add(new Claim("sucursal_id", sucursalId.ToString()));

    var identity = new ClaimsIdentity(keep, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect("/");
}).DisableAntiforgery();

// Auto-registro (autogestion): un visitante crea su propia agencia + usuario Owner y queda
// con sesion iniciada. La agencia nace activa sin plan; elige plan luego en "Mi cuenta".
app.MapPost("/auth/register", async (
    HttpContext http,
    [FromForm] string agencyName,
    [FromForm] string displayName,
    [FromForm] string email,
    [FromForm] string password,
    DokTrino.Application.Auth.ISelfSignupService signup) =>
{
    var result = await signup.SignUpAsync(
        new DokTrino.Application.Auth.SelfSignupRequest(agencyName, displayName, email, password));

    if (!result.Success)
    {
        var msg = Uri.EscapeDataString(result.Error ?? "No se pudo crear la cuenta.");
        return Results.Redirect($"/login?mode=signup&regerror={msg}");
    }

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, result.AdminUserId.ToString()),
        new(ClaimTypes.Name, string.IsNullOrWhiteSpace(displayName) ? result.Email : displayName.Trim()),
        new(ClaimTypes.Email, result.Email),
        new("tenant_id", result.TenantId.ToString()),
        new("tenant_role", TenantRole.Owner.ToString())
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect("/mi-cuenta");
}).DisableAntiforgery();

// Recuperar contrasena (autogestion): envia un enlace de reseteo por correo. Nunca revela si el
// correo existe. El enlace usa el host de la peticion (sirve en dev y en prod tras forwarded headers).
app.MapPost("/auth/forgot", async (
    HttpContext http,
    [FromForm] string email,
    DokTrino.Application.Auth.IPasswordResetService reset) =>
{
    var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";
    var result = await reset.RequestAsync(email, baseUrl);
    if (!result.Success)
    {
        return Results.Redirect($"/recuperar?error={Uri.EscapeDataString(result.Error ?? "No se pudo procesar la solicitud.")}");
    }
    return Results.Redirect("/recuperar?sent=1");
}).DisableAntiforgery();

// Aplica la nueva contrasena usando el token del enlace del correo.
app.MapPost("/auth/reset", async (
    [FromForm] string token,
    [FromForm] string password,
    DokTrino.Application.Auth.IPasswordResetService reset) =>
{
    var result = await reset.ResetAsync(token, password);
    if (!result.Success)
    {
        return Results.Redirect($"/restablecer?token={Uri.EscapeDataString(token)}&error={Uri.EscapeDataString(result.Error ?? "No se pudo restablecer la contrasena.")}");
    }
    return Results.Redirect("/login?reset=1");
}).DisableAntiforgery();

// Inicia el flujo OIDC con Google: arma la URL de challenge y guarda un state (proteccion CSRF).
// Con mode=signup se recuerda el nombre de la agencia para crear el tenant al volver del callback.
app.MapGet("/connect/google", async (
    HttpContext http,
    [FromQuery] string? mode,
    [FromQuery] string? agency,
    DokTrino.Application.Auth.IGoogleSignInService google) =>
{
    var redirectUri = $"{http.Request.Scheme}://{http.Request.Host}/signin-google";
    var state = Guid.NewGuid().ToString("N");
    var url = await google.BuildAuthorizeUrlAsync(redirectUri, state);
    if (url is null) { return Results.Redirect("/login?gerror=" + Uri.EscapeDataString("El ingreso con Google no esta habilitado.")); }

    var cookieOpts = new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = http.Request.IsHttps,
        MaxAge = TimeSpan.FromMinutes(10),
        Path = "/"
    };
    http.Response.Cookies.Append("g_oauth_state", state, cookieOpts);

    var isSignup = string.Equals(mode, "signup", StringComparison.OrdinalIgnoreCase);
    if (isSignup && !string.IsNullOrWhiteSpace(agency))
    {
        http.Response.Cookies.Append("g_signup_agency", Uri.EscapeDataString(agency.Trim()), cookieOpts);
    }
    else
    {
        http.Response.Cookies.Delete("g_signup_agency");
    }
    return Results.Redirect(url);
}).AllowAnonymous();

// Callback de Google: valida el state, intercambia el code y, si el usuario existe y esta activo,
// inicia sesion por cookie. No hay auto-registro: usuarios desconocidos reciben un mensaje claro.
app.MapGet("/signin-google", async (
    HttpContext http,
    [FromQuery] string? code,
    [FromQuery] string? state,
    [FromQuery] string? error,
    DokTrino.Application.Auth.IGoogleSignInService google) =>
{
    if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
    {
        return Results.Redirect("/login?gerror=" + Uri.EscapeDataString("No se completo el ingreso con Google."));
    }

    var expectedState = http.Request.Cookies["g_oauth_state"];
    http.Response.Cookies.Delete("g_oauth_state");

    var signupAgencyRaw = http.Request.Cookies["g_signup_agency"];
    http.Response.Cookies.Delete("g_signup_agency");
    var signupAgency = string.IsNullOrWhiteSpace(signupAgencyRaw) ? null : Uri.UnescapeDataString(signupAgencyRaw);

    if (string.IsNullOrEmpty(state) || !string.Equals(state, expectedState, StringComparison.Ordinal))
    {
        return Results.Redirect("/login?gerror=" + Uri.EscapeDataString("Sesion de ingreso invalida. Intenta de nuevo."));
    }

    var redirectUri = $"{http.Request.Scheme}://{http.Request.Host}/signin-google";
    var result = await google.ResolveAsync(code, redirectUri, signupAgency);
    if (!result.Success)
    {
        // Si venia del formulario de registro, mostramos el error dentro del panel "Crear cuenta".
        if (signupAgency is not null)
        {
            return Results.Redirect("/login?mode=signup&regerror=" + Uri.EscapeDataString(result.Error ?? "No se pudo crear la cuenta con Google."));
        }
        return Results.Redirect("/login?gerror=" + Uri.EscapeDataString(result.Error ?? "No se pudo iniciar sesion con Google."));
    }

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, result.UserId.ToString()),
        new(ClaimTypes.Name, result.DisplayName ?? result.Email ?? string.Empty),
        new(ClaimTypes.Email, result.Email ?? string.Empty)
    };

    string redirect;
    if (result.PlatformRole is not null)
    {
        claims.Add(new Claim("platform_role", result.PlatformRole));
        redirect = "/";
    }
    else
    {
        claims.Add(new Claim("tenant_id", result.TenantId!.Value.ToString()));
        claims.Add(new Claim("tenant_role", result.TenantRole ?? string.Empty));
        redirect = "/";
    }

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Redirect(redirect);
}).AllowAnonymous();

app.MapPost("/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

// API publica de ingestion de leads por agencia. Auth por API key (header X-Api-Key) que resuelve
// el tenant. Permite crear un lead y llenar cualquier campo del embudo desde sistemas externos.
app.MapPost("/api/public/leads", async (
    HttpRequest request,
    DokTrino.Application.Tenancy.ITenantApiService api,
    DokTrino.Application.Tenancy.ApiCreateLeadRequest body,
    CancellationToken ct) =>
{
    var apiKey = request.Headers["X-Api-Key"].ToString();
    if (string.IsNullOrWhiteSpace(apiKey))
    {
        return Results.Json(new { error = "Falta el header X-Api-Key." }, statusCode: 401);
    }
    var tenantId = await api.ResolveTenantAsync(apiKey, ct);
    if (tenantId is null)
    {
        return Results.Json(new { error = "API key invalida o deshabilitada." }, statusCode: 401);
    }
    var result = await api.CreateLeadAsync(tenantId.Value, body, ct);
    return result.Ok
        ? Results.Json(new { ok = true, leadId = result.LeadId }, statusCode: 201)
        : Results.Json(new { ok = false, error = result.Error }, statusCode: 400);
}).AllowAnonymous().DisableAntiforgery();

// Pagina publica de la cotizacion de un lead (HTML del diseno con los datos del lead). La usa el
// boton "Ver cotizacion" y tambien el render de PDF (Chromium navega aqui). Clave: el id del lead.
app.MapGet("/cotizacion/{leadId:guid}", async (
    Guid leadId,
    [FromQuery] Guid? templateId,
    DokTrino.Application.Tenancy.IQuoteRenderService render,
    CancellationToken ct) =>
{
    var html = await render.RenderHtmlAsync(leadId, templateId, ct);
    return html is null ? Results.NotFound() : Results.Content(html, "text/html; charset=utf-8");
}).AllowAnonymous();

// PDF de la cotizacion (render headless de la pagina anterior). Para descargar/ver como PDF.
app.MapGet("/cotizacion/{leadId:guid}/pdf", async (
    Guid leadId,
    [FromQuery] Guid? templateId,
    HttpRequest httpReq,
    DokTrino.Application.Common.IQuotePdfRenderer pdf,
    CancellationToken ct) =>
{
    // Chromium corre en el MISMO contenedor que la app: navega al loopback interno (Kestrel escucha
    // en ASPNETCORE_HTTP_PORTS), no al dominio publico. El contenedor no puede alcanzar su propia URL
    // publica desde adentro (hairpin) y GoToAsync expira. La pagina /cotizacion es AllowAnonymous.
    var port = (Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080").Split(';', ',')[0].Trim();
    var url = $"http://localhost:{port}/cotizacion/{leadId}" + (templateId is Guid t ? $"?templateId={t}" : "");
    var bytes = await pdf.RenderUrlToPdfAsync(url, ct);
    return bytes.Length == 0 ? Results.NotFound() : Results.File(bytes, "application/pdf", $"cotizacion-{leadId}.pdf");
}).AllowAnonymous();

// Descarga del comprobante de pago (PDF). Solo pagos aprobados; el usuario de agencia solo
// puede descargar comprobantes de su propio tenant; el operador de plataforma puede cualquiera.
app.MapGet("/comprobante/{paymentId:guid}", async (
    Guid paymentId,
    HttpContext http,
    DokTrino.Application.Admin.IPaymentReceiptService receipts) =>
{
    var receipt = await receipts.GenerateAsync(paymentId);
    if (receipt is null)
    {
        return Results.NotFound();
    }

    var isOperator = http.User.FindFirst("platform_role") is not null;
    var ownsTenant = Guid.TryParse(http.User.FindFirst("tenant_id")?.Value, out var tid) && tid == receipt.TenantId;
    if (!isOperator && !ownsTenant)
    {
        return Results.Forbid();
    }

    return Results.File(receipt.Content, "application/pdf", receipt.FileName);
}).RequireAuthorization();

// Webhook crudo de Evolution: traduce el evento, deduce el tenant del nombre de instancia,
// valida un token global y persiste el entrante (con difusion SignalR en este mismo proceso).
app.MapPost("/webhooks/evolution", async (
    HttpRequest request,
    IApplicationDbContext db,
    DokTrino.Application.Tenancy.IChatIngestService ingest,
    CancellationToken ct) =>
{
    var master = await db.EvolutionMasterConfigs.FirstOrDefaultAsync(ct);
    var expected = master?.WebhookToken
        ?? Environment.GetEnvironmentVariable("DOKTRINO_EVOLUTION_WEBHOOK_TOKEN");
    if (string.IsNullOrEmpty(expected)) { return Results.StatusCode(503); }

    var provided = request.Headers["x-webhook-token"].ToString();
    if (string.IsNullOrEmpty(provided)) { provided = request.Query["token"].ToString(); }
    if (!string.Equals(provided, expected, StringComparison.Ordinal)) { return Results.Unauthorized(); }

    using var doc = await System.Text.Json.JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
    var parsed = DokTrino.SuperAdmin.RealTime.EvolutionWebhookParser.Parse(doc.RootElement);
    if (parsed is null) { return Results.Ok(new { status = "ignored" }); }

    var result = await ingest.IngestTrustedAsync(parsed.TenantId, parsed.Payload, ct);
    return result == DokTrino.Application.Tenancy.ChatIngestResult.Duplicate
        ? Results.Ok(new { status = "duplicate" })
        : Results.Accepted();
}).AllowAnonymous().DisableAntiforgery();

// Descarga del binario de un documento del archivo digital (stream desde MinIO).
// Tenant-scoped: el query filter del DbContext (cookie) acota al tenant del usuario.
app.MapGet("/archivo-digital/{id:guid}/contenido", async (
    Guid id,
    DokTrino.Application.Tenancy.IArchivoDigitalService svc,
    CancellationToken ct) =>
{
    var d = await svc.DescargarAsync(id, ct);
    if (d is null) { return Results.NotFound(); }
    return Results.File(d.Content, d.Mime, d.FileName);
}).RequireAuthorization();

// Version desplegada: SHA de git + fecha de build (inyectados en la imagen via build-args).
// Anonimo y minimo, para confirmar de un vistazo que produccion corre el ultimo commit.
app.MapGet("/version", () => Results.Json(new
{
    version = DokTrino.SuperAdmin.AppInfo.Version,
    sha = DokTrino.SuperAdmin.AppInfo.BuildSha,
    buildTime = DokTrino.SuperAdmin.AppInfo.BuildTime
})).AllowAnonymous();

// Vista previa de LECTURA (HTML) de office/texto para el visor embebido de la ficha.
// Excel -> tabla, Word -> parrafos, texto -> pre. Tenant-scoped por el query filter.
app.MapGet("/archivo-digital/{id:guid}/preview", async (
    Guid id,
    DokTrino.Application.Tenancy.IArchivoDigitalService svc,
    CancellationToken ct) =>
{
    var d = await svc.DescargarAsync(id, ct);
    if (d is null) { return Results.NotFound(); }
    var html = await DokTrino.Application.Common.OfficeHtmlRenderer.RenderAsync(d.Content, d.Mime, d.FileName, ct);
    return Results.Content(html, "text/html; charset=utf-8");
}).RequireAuthorization();

// Recurso (video/imagen/pdf) de una leccion de capacitacion, stream desde MinIO.
// enableRangeProcessing habilita el seek de <video>. Tenant-scoped por el query
// filter del DbContext (cookie de sesion).
app.MapGet("/capacitaciones/leccion/{id:guid}/recurso", async (
    Guid id,
    DokTrino.Application.Tenancy.ICursoService svc,
    CancellationToken ct) =>
{
    var d = await svc.DescargarRecursoAsync(id, ct);
    if (d is null) { return Results.NotFound(); }
    return Results.File(d.Content, d.Mime, enableRangeProcessing: true);
}).RequireAuthorization();

// Recurso de una leccion del curso, para el colaborador (anonimo). El token de
// encuesta ES la autenticacion: se valida que la leccion sea del tenant del token.
app.MapGet("/capacitaciones/cliente/leccion/{id:guid}/recurso", async (
    Guid id,
    string token,
    DokTrino.Application.Tenancy.IClienteCursoService svc,
    CancellationToken ct) =>
{
    var d = await svc.DescargarLeccionAsync(token, id, ct);
    return d is null ? Results.NotFound() : Results.File(d.Content, d.Mime, enableRangeProcessing: true);
}).AllowAnonymous();

// Endpoint publico consumido por Power BI / conectores externos (spec 2.D5). El token ES la
// autenticacion: se resuelve contra bi_token_uso, acota al tenant del token, ejecuta SOLO
// SELECT con parametros nombrados y registra la ejecucion (duracion/error) en bi_log.
// Descarga de la matriz de retencion en formato AGN. Requiere sesion: el
// exportador va por el DbContext con filtro de tenant, asi que solo puede sacar
// la TRD del tenant en sesion.
app.MapGet("/api/doktrino/trd/{id:guid}/excel", async (
    Guid id,
    DokTrino.Application.Trd.ITrdExcelExporter exporter,
    CancellationToken ct) =>
{
    var archivo = await exporter.ExportarAsync(id, ct);
    return archivo is null
        ? Results.NotFound()
        : Results.File(
            archivo.Value.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            archivo.Value.FileName);
}).RequireAuthorization();

app.MapGet("/api/doktrino/agenda/{id:guid}/excel", async (
    Guid id,
    DokTrino.Application.Trd.IAgendaExcelExporter exporter,
    CancellationToken ct) =>
{
    var archivo = await exporter.ExportarAsync(id, ct);
    return archivo is null
        ? Results.NotFound()
        : Results.File(
            archivo.Value.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            archivo.Value.FileName);
}).RequireAuthorization();

// Listado de usuarios (colaboradores) de las dependencias del TRD, con la URL de su
// enlace. baseUrl sale del request para que la URL funcione en cada entorno.
app.MapGet("/api/doktrino/trd/{id:guid}/usuarios-excel", async (
    Guid id,
    DokTrino.Application.Trd.IUsuariosExcelExporter exporter,
    HttpContext http,
    CancellationToken ct) =>
{
    var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";
    var archivo = await exporter.ExportarAsync(id, baseUrl, ct);
    return archivo is null
        ? Results.NotFound()
        : Results.File(
            archivo.Value.Content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            archivo.Value.FileName);
}).RequireAuthorization();

// Reporte de indicadores de gestion (ingresos, capacitacion, documentos) del tenant en
// sesion, con filtros por TRD, dependencia, serie y rango de fechas. Excel y PDF comparten
// los mismos parametros de consulta: trd, dep, serie (guid) y desde, hasta (yyyy-MM-dd).
static DokTrino.Application.Tenancy.IndicadoresFiltro LeerFiltroIndicadores(HttpRequest req)
{
    static Guid? Guid_(string? v) => Guid.TryParse(v, out var g) ? g : (Guid?)null;
    static DateOnly? Fecha_(string? v) => DateOnly.TryParse(v, out var d) ? d : (DateOnly?)null;
    return new DokTrino.Application.Tenancy.IndicadoresFiltro(
        Guid_(req.Query["trd"]),
        Guid_(req.Query["dep"]),
        Guid_(req.Query["serie"]),
        Fecha_(req.Query["desde"]),
        Fecha_(req.Query["hasta"]));
}

app.MapGet("/api/doktrino/indicadores/excel", async (
    HttpRequest req,
    DokTrino.Application.Tenancy.IIndicadoresService svc,
    DokTrino.Application.Trd.IIndicadoresExcelExporter exporter,
    CancellationToken ct) =>
{
    var reporte = await svc.GenerarAsync(LeerFiltroIndicadores(req), ct);
    var archivo = exporter.Render(reporte);
    return Results.File(
        archivo.Content,
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        archivo.FileName);
}).RequireAuthorization();

app.MapGet("/api/doktrino/indicadores/pdf", async (
    HttpRequest req,
    DokTrino.Application.Tenancy.IIndicadoresService svc,
    DokTrino.Application.Common.IIndicadoresPdfRenderer renderer,
    CancellationToken ct) =>
{
    var reporte = await svc.GenerarAsync(LeerFiltroIndicadores(req), ct);
    var pdf = renderer.Render(reporte);
    var stamp = reporte.GeneradoEn.ToLocalTime().ToString("yyyyMMdd-HHmm");
    return Results.File(pdf, "application/pdf", $"indicadores-{stamp}.pdf");
}).RequireAuthorization();

// PDF de una conversacion con un agente de IA: solo la descarga quien la inicio (lo valida el servicio).
app.MapGet("/api/doktrino/conversaciones/{id:guid}/pdf", async (
    Guid id,
    DokTrino.Application.Tenancy.IConversacionAgenteService svc,
    DokTrino.Application.Common.IConversacionPdfRenderer renderer,
    DokTrino.Application.Common.IApplicationDbContext db,
    DokTrino.Application.Common.ITenantContext tenant,
    CancellationToken ct) =>
{
    var conv = await svc.ObtenerAsync(id, ct);
    if (conv is null) { return Results.NotFound(); }
    var entidad = await db.Tenants.AsNoTracking().Where(t => t.Id == tenant.TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct);
    var pdf = renderer.Render(conv, entidad);
    var nombre = new string(conv.Titulo.Select(ch => char.IsLetterOrDigit(ch) && ch < 128 ? char.ToLowerInvariant(ch) : '-').ToArray());
    nombre = System.Text.RegularExpressions.Regex.Replace(nombre, "-+", "-").Trim('-');
    if (nombre.Length > 50) { nombre = nombre[..50].Trim('-'); }
    var stamp = conv.Actualizada.ToLocalTime().ToString("yyyyMMdd-HHmm");
    return Results.File(pdf, "application/pdf", $"conversacion-{(nombre.Length == 0 ? "agente" : nombre)}-{stamp}.pdf");
}).RequireAuthorization();

app.MapGet("/api/public/bi/{token}", async (
    string token,
    HttpRequest request,
    DokTrino.Application.Tenancy.IBiEjecucionService bi,
    CancellationToken ct) =>
{
    var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    foreach (var q in request.Query) { inputs[q.Key] = q.Value.ToString(); }
    var resultado = await bi.EjecutarAsync(token, inputs, ct);
    return resultado.Ok ? Results.Ok(resultado) : Results.BadRequest(resultado);
}).AllowAnonymous();

app.Run();
