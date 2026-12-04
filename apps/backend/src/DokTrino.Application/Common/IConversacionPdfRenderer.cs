using DokTrino.Application.Tenancy;

namespace DokTrino.Application.Common;

/// <summary>Genera el PDF de una conversacion con un agente de IA. Implementacion en Infrastructure (QuestPDF).</summary>
public interface IConversacionPdfRenderer
{
    byte[] Render(ConversacionDto conversacion, string? entidad);
}
