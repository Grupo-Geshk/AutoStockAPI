namespace AutoStock.Domain.Common;

/// <summary>Base de toda entidad: clave uuid v7 (ordenable por tiempo).</summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();
}

/// <summary>Las entidades marcadas se registran en la auditoría (quién, cuándo, antes y después).</summary>
public interface IAudited
{
    /// <summary>Número visible del documento (C-2289, OC-0388…) para el historial.</summary>
    string AuditRef { get; }
}

public enum ActorType { User, Support, System, AutoClient }

/// <summary>Quién hizo algo: id más el nombre congelado (el nombre puede cambiar después).</summary>
public sealed record Actor(Guid? Id, string Name, ActorType Type = ActorType.User)
{
    public static readonly Actor System = new(null, "Sistema", ActorType.System);
    public static readonly Actor Taller = new(null, "AutoClient (Taller)", ActorType.AutoClient);
    public Stamp Now(DateTimeOffset at) => new(Id, Name, at);
}

/// <summary>Firma de una acción: quién y cuándo. Se guarda como columnas *_by_id, *_by_name, *_at.</summary>
public sealed class Stamp
{
    private Stamp() { ByName = ""; }
    public Stamp(Guid? byId, string byName, DateTimeOffset at) { ById = byId; ByName = byName; At = at; }
    public Guid? ById { get; private set; }
    public string ByName { get; private set; }
    public DateTimeOffset At { get; private set; }
}

/// <summary>Regla de negocio incumplida. La API la devuelve como ProblemDetails con su código.</summary>
public sealed class BusinessRuleException(string code, string message, int status = 409) : Exception(message)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public static class Rule
{
    public static void Ensure(bool condition, string code, string message)
    {
        if (!condition) throw new BusinessRuleException(code, message);
    }

    public static BusinessRuleException NotFound(string what, string message) => new($"{what}.no_existe", message, 404);
    public static BusinessRuleException Invalid(string code, string message) => new(code, message, 422);
}

public static class Money
{
    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    public static decimal R3(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
    /// <summary>Tolerancia de medio centavo al comparar montos.</summary>
    public const decimal Cent = 0.005m;
}

/// <summary>Formato de los números visibles: C-2289, V-10484, FAC-000003.</summary>
public static class DocNumber
{
    public static string Format(string prefix, long n, int pad) => $"{prefix}-{n.ToString().PadLeft(pad, '0')}";
}
