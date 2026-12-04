using System.Globalization;
using System.Text.RegularExpressions;
using DokTrino.Application.Common;
using DokTrino.Application.Tenancy;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DokTrino.Infrastructure.Pdf;

/// <summary>
/// Conversacion con un agente de IA en PDF (QuestPDF, licencia Community): encabezado con el
/// agente, el titulo, la entidad y las fechas; cada mensaje con su autor y hora; las respuestas
/// del agente con el markdown basico interpretado (titulos, listas, negrita, tablas como texto)
/// y debajo las notas de los cerebros que consulto.
/// </summary>
public sealed partial class QuestPdfConversacionRenderer : IConversacionPdfRenderer
{
    private static readonly CultureInfo Co = CultureInfo.GetCultureInfo("es-CO");
    private const string Brand = "#1677C9";
    private const string BrandSoft = "#EAF4FC";
    private const string Ink = "#1F2937";
    private const string Muted = "#6B7280";
    private const string Line = "#E5E7EB";
    private const string Gold = "#B7791F";
    private static readonly string Vineta = ((char)0x2022).ToString();

    public byte[] Render(ConversacionDto c, string? entidad)
    {
        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink).FontFamily("Helvetica").LineHeight(1.35f));
                page.Header().Element(h => Encabezado(h, c, entidad));
                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Spacing(10);
                    foreach (var m in c.Mensajes) { col.Item().Element(e => Mensaje(e, m, c.AgenteNombre, c.UsuarioNombre)); }
                    if (c.Mensajes.Count == 0) { col.Item().Text("La conversacion no tiene mensajes.").FontColor(Muted); }
                });
                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Generado con IA: verifica la informacion en las notas citadas.").FontSize(7.5f).FontColor(Muted);
                    r.ConstantItem(100).AlignRight().Text(t =>
                    {
                        t.Span("Pagina ").FontSize(8).FontColor(Muted);
                        t.CurrentPageNumber().FontSize(8).FontColor(Muted);
                        t.Span(" de ").FontSize(8).FontColor(Muted);
                        t.TotalPages().FontSize(8).FontColor(Muted);
                    });
                });
            });
        }).GeneratePdf();
    }

    private static string Fecha(DateTimeOffset d) => d.ToLocalTime().ToString("dd MMM yyyy HH:mm", Co);

    private static void Encabezado(IContainer container, ConversacionDto c, string? entidad)
    {
        container.PaddingBottom(10).BorderBottom(1).BorderColor(Line).PaddingBottom(8).Column(col =>
        {
            col.Item().Row(r =>
            {
                r.RelativeItem().Column(x =>
                {
                    x.Item().Text("Conversacion con " + c.AgenteNombre).FontSize(9).FontColor(Brand).Bold();
                    x.Item().Text(c.Titulo).FontSize(15).Bold();
                });
                r.ConstantItem(170).AlignRight().Column(x =>
                {
                    if (!string.IsNullOrWhiteSpace(entidad)) { x.Item().AlignRight().Text(entidad).FontSize(8.5f).FontColor(Muted); }
                    if (!string.IsNullOrWhiteSpace(c.UsuarioNombre)) { x.Item().AlignRight().Text(c.UsuarioNombre).FontSize(8.5f).FontColor(Muted); }
                    x.Item().AlignRight().Text("Inicio: " + Fecha(c.Creada)).FontSize(8).FontColor(Muted);
                    x.Item().AlignRight().Text("Ultimo mensaje: " + Fecha(c.Actualizada)).FontSize(8).FontColor(Muted);
                });
            });
        });
    }

    private static void Mensaje(IContainer container, MensajeConversacionDto m, string agente, string? usuario)
    {
        var esUsuario = m.Rol == "user";
        var caja = esUsuario
            ? container.Background(BrandSoft).CornerRadius(6).Padding(9)
            : container.Border(1).BorderColor(Line).CornerRadius(6).Padding(10);
        caja.Column(col =>
        {
            col.Spacing(3);
            col.Item().Text(t =>
            {
                t.Span(esUsuario ? (string.IsNullOrWhiteSpace(usuario) ? "Pregunta" : usuario!) : agente).Bold().FontSize(8.5f).FontColor(esUsuario ? Brand : Ink);
                t.Span("   " + Fecha(m.Fecha)).FontSize(7.5f).FontColor(Muted);
            });
            if (esUsuario) { col.Item().Text(m.Texto); }
            else { Markdown(col, m.Texto); }
            if (!esUsuario && m.Fuentes is not null) { Fuentes(col, m.Fuentes); }
        });
    }

    private static void Fuentes(ColumnDescriptor col, IReadOnlyList<FuenteNotaDto> fuentes)
    {
        var leidas = fuentes.Where(f => f.Leida).Select(f => f.Titulo + (f.Truncada ? " (lectura parcial)" : "")).ToList();
        var vistas = fuentes.Where(f => !f.Leida).Select(f => f.Titulo).ToList();
        col.Item().PaddingTop(5).BorderTop(1).BorderColor(Line).PaddingTop(5).Column(x =>
        {
            if (fuentes.Count == 0)
            {
                x.Item().Text("Respondio sin consultar sus cerebros: no tomes esta respuesta como respaldada por ellos.").FontSize(8).FontColor(Gold);
                return;
            }
            if (leidas.Count > 0)
            {
                x.Item().Text(t =>
                {
                    t.Span("Notas leidas: ").Bold().FontSize(8).FontColor(Muted);
                    t.Span(string.Join("; ", leidas)).FontSize(8).FontColor(Muted);
                });
            }
            else
            {
                x.Item().Text("No abrio ninguna nota completa: se baso en fragmentos de la busqueda.").FontSize(8).FontColor(Gold);
            }
            if (vistas.Count > 0)
            {
                x.Item().Text(t =>
                {
                    t.Span("Vistas en la busqueda: ").Bold().FontSize(7.5f).FontColor(Muted);
                    t.Span(string.Join("; ", vistas)).FontSize(7.5f).FontColor(Muted);
                });
            }
        });
    }

    // ------------------------------------------------ markdown basico

    private static void Markdown(ColumnDescriptor col, string texto)
    {
        foreach (var crudo in (texto ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var linea = crudo.TrimEnd();
            var t = linea.TrimStart();
            if (t.Length == 0) { col.Item().Height(3); continue; }

            // Tablas: se omite la fila separadora y las celdas van en una linea.
            if (t.StartsWith('|'))
            {
                if (SeparadorTabla().IsMatch(t)) { continue; }
                var celdas = t.Trim('|').Split('|').Select(x => x.Trim());
                col.Item().PaddingLeft(4).Text(x => Inline(x, string.Join("   |   ", celdas), 8.5f, false));
                continue;
            }
            var h = Titulo().Match(t);
            if (h.Success)
            {
                var nivel = h.Groups[1].Value.Length;
                col.Item().PaddingTop(4).Text(x => Inline(x, h.Groups[2].Value, nivel == 1 ? 13 : nivel == 2 ? 12 : 11, true));
                continue;
            }
            var v = ItemLista().Match(linea);
            if (v.Success)
            {
                var sangria = Math.Min(v.Groups[1].Value.Length / 2, 3) * 12;
                var marca = char.IsDigit(v.Groups[2].Value[0]) ? v.Groups[2].Value : Vineta;
                col.Item().PaddingLeft(6 + sangria).Row(r =>
                {
                    r.ConstantItem(16).Text(marca);
                    r.RelativeItem().Text(x => Inline(x, v.Groups[3].Value, 10, false));
                });
                continue;
            }
            if (t.StartsWith('>'))
            {
                col.Item().BorderLeft(2).BorderColor(Line).PaddingLeft(8).Text(x => Inline(x, t.TrimStart('>', ' '), 10, false));
                continue;
            }
            if (t is "---" or "***" or "___") { col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Line); continue; }
            col.Item().Text(x => Inline(x, t, 10, false));
        }
    }

    /// <summary>Texto con **negrita**; quita `codigo`, [enlaces](url) y [[notas]] dejando el texto.</summary>
    private static void Inline(TextDescriptor x, string texto, float tam, bool negrita)
    {
        var limpio = EnlaceMd().Replace(texto, "$1");
        limpio = EnlaceNota().Replace(limpio, m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value);
        limpio = limpio.Replace("`", "");
        var partes = limpio.Split("**");
        for (var i = 0; i < partes.Length; i++)
        {
            if (partes[i].Length == 0) { continue; }
            var span = x.Span(partes[i]).FontSize(tam);
            if (negrita || i % 2 == 1) { span.Bold(); }
        }
    }

    [GeneratedRegex(@"^\|?[\s:|-]+\|?$")]
    private static partial Regex SeparadorTabla();

    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex Titulo();

    [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")]
    private static partial Regex ItemLista();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex EnlaceMd();

    [GeneratedRegex(@"\[\[([^\]|]+)(?:\|([^\]]+))?\]\]")]
    private static partial Regex EnlaceNota();
}
