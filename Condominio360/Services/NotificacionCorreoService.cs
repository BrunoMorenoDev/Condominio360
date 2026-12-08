using System.Net;
using Condominio360.Models;

namespace Condominio360.Services;

/// <summary>
/// Notificaciones de Condominio360 por correo electrónico.
/// Esta clase solo decide QUÉ se envía (destinatarios, asunto y contenido); el CÓMO lo resuelve
/// <see cref="IEnviadorCorreo"/>. No conoce MailKit: el adaptador <see cref="MailKitAdapter"/>
/// traduce el envío a la librería (patrón Adapter).
/// Un fallo en el envío se registra en el log, pero nunca impide la operación principal
/// (la visita queda registrada aunque el correo no salga).
/// Patrón Singleton: no guarda estado, así que se registra con AddSingleton (una sola instancia).
/// </summary>
public class NotificacionCorreoService
{
    private readonly IEnviadorCorreo _enviador;
    private readonly ILogger<NotificacionCorreoService> _logger;

    public NotificacionCorreoService(IEnviadorCorreo enviador, ILogger<NotificacionCorreoService> logger)
    {
        _enviador = enviador;
        _logger = logger;
    }

    /// <summary>
    /// Avisa a los guardias que un residente autorizó una visita.
    /// Devuelve cuántos guardias fueron notificados (0 si no se envió).
    /// </summary>
    public async Task<int> NotificarVisitaAutorizadaAsync(
        Visita visita, string unidad, string residente, IEnumerable<string> correosGuardias, string? enlaceGarita)
    {
        var asunto = $"Nueva visita: {visita.NombreVisitante} · Unidad {unidad} · {visita.FechaEsperada:dd/MM/yyyy}";
        var (html, texto) = CrearCuerpo(visita, unidad, residente, enlaceGarita);

        var notificados = await _enviador.EnviarAsync(correosGuardias, asunto, html, texto);
        if (notificados > 0)
            _logger.LogInformation("Visita {Id} notificada por correo a {Total} guardia(s).", visita.Id, notificados);
        else
            _logger.LogWarning("La visita {Id} no se notificó por correo (ver el mensaje anterior del log).", visita.Id);
        return notificados;
    }

    private static (string Html, string Texto) CrearCuerpo(Visita visita, string unidad, string residente, string? enlaceGarita)
    {
        var placa = string.IsNullOrWhiteSpace(visita.PlacaVehiculo) ? "Sin vehículo" : visita.PlacaVehiculo;
        var fecha = visita.FechaEsperada.ToString("dd/MM/yyyy");

        string H(string? texto) => WebUtility.HtmlEncode(texto ?? string.Empty);

        var boton = string.IsNullOrWhiteSpace(enlaceGarita)
            ? string.Empty
            : $"""<p style="margin:24px 0 0"><a href="{H(enlaceGarita)}" style="background:#0d6efd;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none">Abrir garita</a></p>""";

        var html = $"""
            <div style="font-family:Arial,Helvetica,sans-serif;max-width:560px;color:#212529">
              <h2 style="color:#0d6efd;margin-bottom:4px">Nueva visita autorizada</h2>
              <p style="margin-top:0;color:#6c757d">Un residente registró una visita. Verifique la identidad del visitante al momento del ingreso.</p>
              <table style="border-collapse:collapse;width:100%">
                <tr><td style="padding:6px 0;width:40%"><b>Visitante</b></td><td>{H(visita.NombreVisitante)}</td></tr>
                <tr><td style="padding:6px 0"><b>Cédula</b></td><td>{H(visita.CedulaVisitante)}</td></tr>
                <tr><td style="padding:6px 0"><b>Placa</b></td><td>{H(placa)}</td></tr>
                <tr><td style="padding:6px 0"><b>Unidad</b></td><td>{H(unidad)}</td></tr>
                <tr><td style="padding:6px 0"><b>Autorizada por</b></td><td>{H(residente)}</td></tr>
                <tr><td style="padding:6px 0"><b>Fecha esperada</b></td><td>{fecha}</td></tr>
              </table>
              {boton}
              <p style="margin-top:24px;font-size:12px;color:#6c757d">Mensaje automático de Condominio360. No responda a este correo.</p>
            </div>
            """;

        var texto = $"""
            Nueva visita autorizada - Condominio360

            Visitante: {visita.NombreVisitante}
            Cédula: {visita.CedulaVisitante}
            Placa: {placa}
            Unidad: {unidad}
            Autorizada por: {residente}
            Fecha esperada: {fecha}
            {(string.IsNullOrWhiteSpace(enlaceGarita) ? string.Empty : $"\nGarita: {enlaceGarita}")}
            """;

        return (html, texto);
    }
}
