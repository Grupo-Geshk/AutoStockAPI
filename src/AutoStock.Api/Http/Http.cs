using System.Security.Cryptography;
using System.Text;
using AutoStock.Application.Abstractions;
using AutoStock.Application.Common;
using AutoStock.Domain.Audit;
using AutoStock.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AutoStock.Api.Http;

/// <summary>
/// Errores como ProblemDetails. Las reglas del negocio llevan "code" (estable, para el front) y un
/// mensaje en español para mostrar tal cual. Los errores inesperados no exponen detalles.
/// </summary>
public sealed class ErrorHandler(IProblemDetailsService problems, ILogger<ErrorHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, code, title) = ex switch
        {
            BusinessRuleException b => (b.Status, b.Code, b.Message),
            DbUpdateConcurrencyException => (409, "concurrencia", "Alguien más cambió este registro. Vuelve a cargar y repite la acción."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (409, "duplicado", "Ya existe un registro con esos datos."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.CheckViolation } pg } =>
                (409, "regla_base", CheckMessage(pg.ConstraintName)),
            BadHttpRequestException bad => (400, "solicitud_invalida", bad.Message),
            OperationCanceledException when ct.IsCancellationRequested => (499, "cancelada", "La solicitud se canceló."),
            _ => (500, "error_interno", "Ocurrió un error inesperado. Ya quedó registrado."),
        };
        if (status >= 500) log.LogError(ex, "Error no controlado en {Path}", http.Request.Path);
        else log.LogInformation("Regla {Code} en {Path}: {Message}", code, http.Request.Path, title);

        http.Response.StatusCode = status;
        var pd = new ProblemDetails { Status = status, Title = title, Type = $"https://autostock/errores/{code}" };
        pd.Extensions["code"] = code;
        pd.Extensions["traceId"] = http.TraceIdentifier;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = pd, Exception = ex });
    }

    private static string CheckMessage(string? constraint) => constraint switch
    {
        "ck_lot_places_qty" => "No hay existencias suficientes en esa ubicación.",
        "ck_products_active_price" => "Una pieza activa necesita precio.",
        _ => "El dato no cumple una regla de la base de datos.",
    };
}

/// <summary>
/// Idempotency-Key: si el front reintenta un cobro, una entrega o un alta (por red lenta), recibe la
/// misma respuesta y no se duplica nada. Obligatoria en las acciones que mueven dinero o existencias.
/// </summary>
public sealed class IdempotencyFilter(bool required) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(key))
        {
            if (required) throw new BusinessRuleException("idempotencia.falta", "Falta la cabecera Idempotency-Key.", 400);
            return await next(ctx);
        }
        Rule.Ensure(key.Length is >= 8 and <= 100, "idempotencia.clave", "Idempotency-Key debe tener entre 8 y 100 caracteres.");

        var db = http.RequestServices.GetRequiredService<IAppDbContext>();
        var me = http.RequestServices.GetRequiredService<ICurrentUser>();
        var clock = http.RequestServices.GetRequiredService<IClock>();
        var requestHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{http.Request.Method} {http.Request.Path}{http.Request.QueryString}")));
        var scoped = $"{me.Actor.Id?.ToString() ?? me.Actor.Name}:{key}";

        var prior = await db.Idempotency.AsNoTracking().FirstOrDefaultAsync(r => r.Key == scoped, http.RequestAborted);
        if (prior is not null)
        {
            Rule.Ensure(prior.RequestHash == requestHash, "idempotencia.reutilizada", "Esa Idempotency-Key ya se usó para otra acción.");
            http.Response.Headers["Idempotent-Replay"] = "true";
            return Results.Text(prior.ResponseBody ?? "", "application/json", Encoding.UTF8, prior.StatusCode);
        }

        var result = await next(ctx);
        var (status, body) = result switch
        {
            IStatusCodeHttpResult { StatusCode: { } sc } r when r is IValueHttpResult v => (sc, Json.Write(v.Value)),
            IStatusCodeHttpResult { StatusCode: { } sc } => (sc, (string?)null),
            null => (204, null),
            _ => (200, Json.Write(result)),
        };
        if (status < 300)
        {
            db.Idempotency.Add(new IdempotencyRecord(scoped, me.Actor.Id, requestHash, status, body, clock.Now));
            try { await db.SaveChangesAsync(http.RequestAborted); }
            catch (DbUpdateException) { /* otra petición con la misma clave terminó primero: la respuesta es la misma */ }
        }
        return result;
    }
}

public static class EndpointExtensions
{
    /// <summary>Acción que cambia dinero o existencias: exige Idempotency-Key.</summary>
    public static RouteHandlerBuilder Idempotent(this RouteHandlerBuilder b, bool required = true) => b.AddEndpointFilter(new IdempotencyFilter(required));
}
