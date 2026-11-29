using DokTrino.Domain.Common;

namespace DokTrino.Domain.Entities;

/// <summary>
/// CEREBRO: base de conocimiento del tenant hecha de notas markdown enlazadas al estilo
/// Obsidian ([[Titulo de otra nota]]). Sirve para normativa, procesos, manuales o el
/// conocimiento de un cliente. Portado del modulo de ECOREX (ADR-0200), ola 1: cerebros
/// por tenant. Nada se borra fisicamente: archivar conserva el cerebro y sus notas.
/// Todos los miembros del tenant lo leen; solo Owner/Admin lo administra.
/// </summary>
public class Cerebro : TenantEntity
{
    /// <summary>Identificador corto para la URL (/cerebros/{slug}). Unico por tenant entre los activos.</summary>
    public string Slug { get; set; } = "";

    public string Nombre { get; set; } = "";
    public string? Descripcion { get; set; }

    public Guid? CategoriaId { get; set; }
    public CategoriaCerebro? Categoria { get; set; }

    public string? CreadoPorNombre { get; set; }

    public bool Archivado { get; set; }
    public DateTimeOffset? ArchivadoEn { get; set; }
    public string? ArchivadoPorNombre { get; set; }

    /// <summary>
    /// Plantilla de plataforma de la que se sembro (ola 2). Null = cerebro propio del tenant.
    /// Sin FK: la plantilla vive fuera del tenant.
    /// </summary>
    public Guid? PlantillaOrigenId { get; set; }

    /// <summary>
    /// Sembrado BLOQUEADO: solo lectura en el tenant (ni Owner/Admin lo edita) y se
    /// re-sincroniza en cada publicacion del Super Admin. Libre = copia editable que ya no
    /// se sincroniza.
    /// </summary>
    public bool Bloqueado { get; set; }

    /// <summary>Version de la plantilla aplicada por ultima vez (sembrados).</summary>
    public int? VersionPlantilla { get; set; }

    /// <summary>
    /// Referencia de la IA documental (ola 3): la generacion del Procedimiento TRD consulta
    /// este cerebro (buscar_notas / ver_nota) antes de redactar. En un sembrado bloqueado
    /// lo decide la plantilla.
    /// </summary>
    public bool UsoIa { get; set; }

    public ICollection<NotaCerebro> Notas { get; set; } = new List<NotaCerebro>();
}

/// <summary>Categoria de cerebros del tenant: agrupa y filtra la galeria. La administra Owner/Admin.</summary>
public class CategoriaCerebro : TenantEntity
{
    public string Nombre { get; set; } = "";

    /// <summary>Color de acento de la tarjeta (#RRGGBB).</summary>
    public string? Color { get; set; }

    public int Orden { get; set; }

    public bool Archivada { get; set; }
}

/// <summary>
/// Nota de un cerebro: titulo + contenido markdown. Los enlaces [[Titulo]] apuntan a otras
/// notas del mismo cerebro por su <see cref="TituloClave"/> (titulo normalizado), que es
/// unico por cerebro entre las notas activas y sera la llave de sincronizacion con las
/// plantillas del Super Admin (ola 2).
/// </summary>
public class NotaCerebro : TenantEntity
{
    public Guid CerebroId { get; set; }
    public Cerebro Cerebro { get; set; } = null!;

    public string Titulo { get; set; } = "";

    /// <summary>Titulo normalizado (minusculas, espacios colapsados): llave de los enlaces.</summary>
    public string TituloClave { get; set; } = "";

    public string Contenido { get; set; } = "";

    /// <summary>
    /// Carpeta de la nota dentro del cerebro ("02 Resoluciones/2026"), como en el vault de
    /// Obsidian del que se importo. Null = raiz. Solo organiza: los [[enlaces]] van por titulo.
    /// </summary>
    public string? Carpeta { get; set; }

    /// <summary>Color del nodo en el grafo (#RRGGBB), elegido por el administrador. Null = el de siempre.</summary>
    public string? Color { get; set; }

    public string? ActualizadoPorNombre { get; set; }

    public bool Archivada { get; set; }
    public DateTimeOffset? ArchivadaEn { get; set; }
    public string? ArchivadaPorNombre { get; set; }
}
