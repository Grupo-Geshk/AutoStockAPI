using AutoStock.Domain.Common;

namespace AutoStock.Domain.Catalog;

public enum ImportStatus { Aplicada, Deshecha }

/// <summary>
/// Una carga de inventario desde Excel (la primera del local o una posterior). Recuerda qué creó y qué
/// cambió para poder deshacerla mientras nada de lo cargado se haya usado.
/// </summary>
public sealed class ImportBatch : Entity, IAudited
{
    private ImportBatch() { Number = FileName = ByName = CreatedJson = SummaryJson = ""; }

    public ImportBatch(string number, string fileName, Actor by, DateTimeOffset now)
    {
        Number = number;
        FileName = fileName.Trim().Length == 0 ? "inventario" : fileName.Trim();
        ById = by.Id;
        ByName = by.Name;
        CreatedAt = now;
        Status = ImportStatus.Aplicada;
        CreatedJson = "{}";
        SummaryJson = "{}";
    }

    /// <summary>CARGA-001: va en la referencia de los movimientos de entrada.</summary>
    public string Number { get; private set; }
    public string FileName { get; private set; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public ImportStatus Status { get; private set; }

    public int ProductsCreated { get; set; }
    public int ProductsUpdated { get; set; }
    public decimal Units { get; set; }
    public decimal Value { get; set; }

    /// <summary>Ids de lo creado y valores anteriores de lo actualizado (jsonb). Solo para deshacer.</summary>
    public string CreatedJson { get; set; }
    /// <summary>Totales para mostrar (jsonb).</summary>
    public string SummaryJson { get; set; }
    /// <summary>Huella del plan aplicado: el mismo archivo con las mismas decisiones no se carga dos veces.</summary>
    public string? PlanHash { get; set; }

    /// <summary>
    /// Un archivo grande se aplica en partes (cada petición termina en segundos). Todas comparten el grupo:
    /// para la persona es una sola carga y se deshace entera.
    /// </summary>
    public Guid? GroupId { get; set; }
    public int Part { get; set; } = 1;
    public int Parts { get; set; } = 1;

    public Stamp? Undone { get; private set; }

    public string AuditRef => Number;

    public void MarkUndone(Actor by, DateTimeOffset now)
    {
        Rule.Ensure(Status == ImportStatus.Aplicada, "carga.deshecha", $"La carga {Number} ya se deshizo.");
        Status = ImportStatus.Deshecha;
        Undone = by.Now(now);
    }
}
