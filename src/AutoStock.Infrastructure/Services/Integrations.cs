using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AutoStock.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoStock.Infrastructure.Services;

// ---- Correo -------------------------------------------------------------------------------------

public sealed class EmailOptions
{
    /// <summary>Clave de Resend (RESEND__APIKEY). Sin clave, los correos solo se escriben en el log.</summary>
    public string? ApiKey { get; set; }
    public string From { get; set; } = "Auto Stock <no-reply@autostock.local>";
}

/// <summary>Envía con la API de Resend. En desarrollo (sin clave) escribe el correo en el log.</summary>
public sealed class EmailSender(HttpClient http, IOptions<EmailOptions> options, ILogger<EmailSender> log) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string html, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
        {
            log.LogWarning("Correo sin enviar (falta RESEND__APIKEY). Para: {To} · Asunto: {Subject}\n{Body}", to, subject, html);
            return;
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
        {
            Content = JsonContent.Create(new { from = o.From, to = new[] { to }, subject, html }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiKey);
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"Resend respondió {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync(ct)}");
    }
}

// ---- Facturación electrónica ---------------------------------------------------------------------

/// <summary>
/// PAC pendiente: el cliente todavía no eligió proveedor. Las facturas se emiten internamente con
/// estado "sin_pac" y no se encola nada. Cuando se elija, se agrega una implementación nueva de
/// IFiscalProvider y se registra en lugar de esta.
/// </summary>
public sealed class NullFiscalProvider : IFiscalProvider
{
    public bool IsConfigured => false;
    public Task<FiscalResult> IssueInvoiceAsync(Guid invoiceId, CancellationToken ct = default) =>
        Task.FromResult(new FiscalResult(false, "sin_pac", null, null, null, "No hay proveedor de facturación electrónica configurado."));
}

// ---- AutoClient (Taller) ----------------------------------------------------------------------

public sealed class AutoClientOptions
{
    /// <summary>URL de la API de AutoClient (AUTOCLIENT__BASEURL). Vacía: la integración queda apagada.</summary>
    public string? BaseUrl { get; set; }
    /// <summary>Clave que AutoStock usa para llamar a AutoClient (AUTOCLIENT__OUTBOUNDKEY).</summary>
    public string? OutboundKey { get; set; }
    /// <summary>Clave que AutoClient usa para llamar a AutoStock (AUTOCLIENT__INBOUNDKEY).</summary>
    public string? InboundKey { get; set; }
}

/// <summary>
/// Llamadas a AutoClient. El contrato (rutas y formato) queda por acordar con el backend de
/// AutoClient; estas rutas son la propuesta de docs/BACKEND_NET.md.
/// </summary>
public sealed class AutoClientGateway(HttpClient http, IOptions<AutoClientOptions> options) : IAutoClientGateway
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly AutoClientOptions o = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.BaseUrl) && !string.IsNullOrWhiteSpace(o.OutboundKey);

    public async Task<IReadOnlyList<AutoClientCustomer>> SearchCustomersAsync(string query, CancellationToken ct = default)
    {
        if (!IsConfigured) return [];
        using var res = await SendAsync(HttpMethod.Get, $"api/integrations/autostock/customers?q={Uri.EscapeDataString(query)}", null, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<List<AutoClientCustomer>>(JsonOpts, ct) ?? [];
    }

    public async Task<AutoClientCustomer?> GetCustomerAsync(string id, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        using var res = await SendAsync(HttpMethod.Get, $"api/integrations/autostock/customers/{Uri.EscapeDataString(id)}", null, ct);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<AutoClientCustomer>(JsonOpts, ct);
    }

    public async Task PublishAsync(string eventType, string payloadJson, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new InvalidOperationException("La integración con AutoClient no está configurada.");
        var body = $"{{\"type\":{JsonSerializer.Serialize(eventType)},\"payload\":{payloadJson}}}";
        using var res = await SendAsync(HttpMethod.Post, "api/integrations/autostock/events", body, ct);
        res.EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? json, CancellationToken ct)
    {
        var req = new HttpRequestMessage(method, new Uri(new Uri(o.BaseUrl!.TrimEnd('/') + "/"), path));
        req.Headers.Add("X-Api-Key", o.OutboundKey);
        if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return http.SendAsync(req, ct);
    }
}
