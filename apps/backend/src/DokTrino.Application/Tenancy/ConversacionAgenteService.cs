using System.Text.Json;
using DokTrino.Application.Common;
using DokTrino.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace DokTrino.Application.Tenancy;

// ---------------------------------------------------------------- DTOs

/// <summary>Conversacion en la lista del agente (sin mensajes).</summary>
public sealed record ConversacionResumenDto(Guid Id, string Titulo, int Mensajes, DateTimeOffset Actualizada);

public sealed record MensajeConversacionDto(string Rol, string Texto, IReadOnlyList<FuenteNotaDto>? Fuentes, DateTimeOffset Fecha);

public sealed record ConversacionDto(
    Guid Id, Guid AgentId, string AgenteNombre, string Titulo, string? UsuarioNombre,
    DateTimeOffset Creada, DateTimeOffset Actualizada, IReadOnlyList<MensajeConversacionDto> Mensajes);

/// <summary>Resultado de enviar un mensaje: la conversacion (creada si era nueva) y la respuesta del agente.</summary>
public sealed record EnvioConversacionDto(Guid ConversacionId, bool Ok, string? Error, MensajeConversacionDto? Respuesta);

// ---------------------------------------------------------------- contrato

/// <summary>
/// Chat persistente con los agentes de IA. Cada conversacion es PRIVADA de quien la inicio (ademas
/// del filtro de tenant): ningun otro usuario la lista, la abre ni la descarga. Nada se borra:
/// archivar la oculta.
/// </summary>
public interface IConversacionAgenteService
{
    Task<IReadOnlyList<ConversacionResumenDto>> ListarAsync(Guid agentId, CancellationToken ct = default);
    Task<ConversacionDto?> ObtenerAsync(Guid conversacionId, CancellationToken ct = default);

    /// <summary>
    /// Guarda la pregunta, consulta al agente con el historial (ultimos 20 turnos) y guarda su
    /// respuesta con las fuentes. conversacionId null = conversacion nueva.
    /// </summary>
    Task<EnvioConversacionDto> EnviarAsync(Guid agentId, Guid? conversacionId, string texto, CancellationToken ct = default);

    Task RenombrarAsync(Guid conversacionId, string titulo, CancellationToken ct = default);
    Task ArchivarAsync(Guid conversacionId, CancellationToken ct = default);
}

// ---------------------------------------------------------------- implementacion

public sealed class ConversacionAgenteService : IConversacionAgenteService
{
    public const int MaxTitulo = 200;
    public const int MaxMensaje = 20_000;
    private const int TurnosContexto = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IApplicationDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IAiInferenceService _ia;
    private readonly TimeProvider _clock;

    public ConversacionAgenteService(IApplicationDbContext db, ITenantContext tenant, IAiInferenceService ia, TimeProvider clock)
    {
        _db = db;
        _tenant = tenant;
        _ia = ia;
        _clock = clock;
    }

    private Guid Usuario => _tenant.UserId ?? throw new InvalidOperationException("Debes iniciar sesion para usar el chat.");
    private Guid TenantId => _tenant.TenantId ?? throw new InvalidOperationException("No hay una entidad activa.");

    /// <summary>Conversaciones activas del usuario actual (el filtro de tenant ya acota).</summary>
    private IQueryable<ConversacionAgente> Mias()
    {
        var uid = Usuario;
        return _db.ConversacionesAgente.Where(c => c.UsuarioId == uid && !c.Archivada);
    }

    public async Task<IReadOnlyList<ConversacionResumenDto>> ListarAsync(Guid agentId, CancellationToken ct = default) =>
        await Mias().AsNoTracking()
            .Where(c => c.AgentId == agentId)
            .OrderByDescending(c => c.UpdatedAt ?? c.CreatedAt)
            .Select(c => new ConversacionResumenDto(c.Id, c.Titulo, c.Mensajes.Count, c.UpdatedAt ?? c.CreatedAt))
            .Take(100)
            .ToListAsync(ct);

    public async Task<ConversacionDto?> ObtenerAsync(Guid conversacionId, CancellationToken ct = default)
    {
        var c = await Mias().AsNoTracking().FirstOrDefaultAsync(x => x.Id == conversacionId, ct);
        if (c is null) { return null; }
        var agente = await _db.AiAgents.AsNoTracking().Where(a => a.Id == c.AgentId).Select(a => a.Name).FirstOrDefaultAsync(ct) ?? "Agente";
        var usuario = await _db.PlatformUsers.AsNoTracking().Where(u => u.Id == c.UsuarioId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
        var mensajes = await _db.MensajesConversacion.AsNoTracking()
            .Where(m => m.ConversacionId == c.Id)
            .OrderBy(m => m.Orden)
            .Select(m => new { m.Rol, m.Texto, m.FuentesJson, m.CreatedAt })
            .ToListAsync(ct);
        return new ConversacionDto(c.Id, c.AgentId, agente, c.Titulo, usuario, c.CreatedAt, c.UpdatedAt ?? c.CreatedAt,
            mensajes.Select(m => new MensajeConversacionDto(m.Rol, m.Texto, LeerFuentes(m.FuentesJson), m.CreatedAt)).ToList());
    }

    public async Task<EnvioConversacionDto> EnviarAsync(Guid agentId, Guid? conversacionId, string texto, CancellationToken ct = default)
    {
        var pregunta = (texto ?? "").Trim();
        if (pregunta.Length == 0) { return new EnvioConversacionDto(conversacionId ?? Guid.Empty, false, "Escribe un mensaje.", null); }
        if (pregunta.Length > MaxMensaje) { return new EnvioConversacionDto(conversacionId ?? Guid.Empty, false, $"El mensaje admite maximo {MaxMensaje} caracteres.", null); }
        if (!await _db.AiAgents.AsNoTracking().AnyAsync(a => a.Id == agentId, ct))
        {
            return new EnvioConversacionDto(conversacionId ?? Guid.Empty, false, "El agente no existe.", null);
        }

        ConversacionAgente conv;
        if (conversacionId is Guid cid)
        {
            conv = await Mias().FirstOrDefaultAsync(x => x.Id == cid && x.AgentId == agentId, ct)
                   ?? throw new InvalidOperationException("La conversacion no existe.");
        }
        else
        {
            conv = new ConversacionAgente { TenantId = TenantId, AgentId = agentId, UsuarioId = Usuario, Titulo = TituloDe(pregunta) };
            _db.ConversacionesAgente.Add(conv);
        }

        var orden = await _db.MensajesConversacion.Where(m => m.ConversacionId == conv.Id).Select(m => (int?)m.Orden).MaxAsync(ct) ?? 0;
        _db.MensajesConversacion.Add(new MensajeConversacion { TenantId = conv.TenantId, ConversacionId = conv.Id, Orden = orden + 1, Rol = "user", Texto = pregunta });
        conv.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);

        // Historial para el modelo: los ultimos turnos de ESTA conversacion (incluye la pregunta).
        var historial = await _db.MensajesConversacion.AsNoTracking()
            .Where(m => m.ConversacionId == conv.Id)
            .OrderByDescending(m => m.Orden).Take(TurnosContexto)
            .Select(m => new { m.Orden, m.Rol, m.Texto })
            .ToListAsync(ct);
        var turnos = historial.OrderBy(m => m.Orden).Select(m => new AiChatTurn(m.Rol, m.Texto)).ToList();

        var res = await _ia.ConversarAsync(agentId, turnos, ct);
        if (!res.Ok || string.IsNullOrWhiteSpace(res.Text))
        {
            // La pregunta queda guardada; la respuesta fallida no.
            return new EnvioConversacionDto(conv.Id, false, res.Error ?? "El agente no respondio; intenta de nuevo.", null);
        }

        var respuesta = new MensajeConversacion
        {
            TenantId = conv.TenantId, ConversacionId = conv.Id, Orden = orden + 2, Rol = "model", Texto = res.Text!,
            FuentesJson = res.Fuentes is null ? null : JsonSerializer.Serialize(res.Fuentes, Json)
        };
        _db.MensajesConversacion.Add(respuesta);
        conv.UpdatedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);
        return new EnvioConversacionDto(conv.Id, true, null, new MensajeConversacionDto("model", respuesta.Texto, res.Fuentes, respuesta.CreatedAt));
    }

    public async Task RenombrarAsync(Guid conversacionId, string titulo, CancellationToken ct = default)
    {
        var t = string.Join(' ', (titulo ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (t.Length == 0) { throw new InvalidOperationException("El titulo es obligatorio."); }
        if (t.Length > MaxTitulo) { t = t[..MaxTitulo]; }
        var c = await Mias().FirstOrDefaultAsync(x => x.Id == conversacionId, ct)
                ?? throw new InvalidOperationException("La conversacion no existe.");
        c.Titulo = t;
        await _db.SaveChangesAsync(ct);
    }

    public async Task ArchivarAsync(Guid conversacionId, CancellationToken ct = default)
    {
        var c = await Mias().FirstOrDefaultAsync(x => x.Id == conversacionId, ct)
                ?? throw new InvalidOperationException("La conversacion no existe.");
        c.Archivada = true;
        c.ArchivadaEn = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Titulo a partir de la primera pregunta: una linea, maximo 80 caracteres.</summary>
    public static string TituloDe(string pregunta)
    {
        var t = string.Join(' ', (pregunta ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (t.Length == 0) { return "Conversacion"; }
        return t.Length <= 80 ? t : t[..77].TrimEnd() + "...";
    }

    private static IReadOnlyList<FuenteNotaDto>? LeerFuentes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) { return null; }
        try { return JsonSerializer.Deserialize<List<FuenteNotaDto>>(json, Json); }
        catch (JsonException) { return null; }
    }
}
