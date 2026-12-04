using DokTrino.Domain.Common;

namespace DokTrino.Domain.Entities;

/// <summary>
/// Conversacion de un usuario con un agente de IA (chat de Agentes TRD). Entidad TENANT-SCOPED y
/// ademas PRIVADA de su usuario: solo quien la inicio la ve. Nada se borra fisicamente: archivar
/// la oculta de la lista.
/// </summary>
public class ConversacionAgente : TenantEntity
{
    public Guid AgentId { get; set; }

    /// <summary>PlatformUser que inicio la conversacion (el unico que la ve).</summary>
    public Guid UsuarioId { get; set; }

    /// <summary>Titulo visible (por defecto, el inicio de la primera pregunta).</summary>
    public string Titulo { get; set; } = "";

    public bool Archivada { get; set; }
    public DateTimeOffset? ArchivadaEn { get; set; }

    public ICollection<MensajeConversacion> Mensajes { get; set; } = new List<MensajeConversacion>();
}

/// <summary>Un mensaje de la conversacion: del usuario ("user") o del agente ("model").</summary>
public class MensajeConversacion : TenantEntity
{
    public Guid ConversacionId { get; set; }
    public ConversacionAgente Conversacion { get; set; } = null!;

    /// <summary>Orden dentro de la conversacion (1, 2, 3...).</summary>
    public int Orden { get; set; }

    /// <summary>"user" | "model".</summary>
    public string Rol { get; set; } = "user";

    public string Texto { get; set; } = "";

    /// <summary>
    /// Notas de cerebros que el agente consulto para esta respuesta (JSON de FuenteNotaDto).
    /// Null = el agente no tenia cerebros; "[]" = los tenia pero respondio sin consultarlos.
    /// </summary>
    public string? FuentesJson { get; set; }
}
