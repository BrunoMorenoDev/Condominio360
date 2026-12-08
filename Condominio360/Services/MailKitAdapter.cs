using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Condominio360.Services;

/// <summary>
/// Patrón Adapter (Adaptador).
/// Adapta la API de la librería externa MailKit (MimeMessage, MailboxAddress, SmtpClient…)
/// a la interfaz <see cref="IEnviadorCorreo"/> que usa la aplicación.
/// Es la ÚNICA clase del proyecto que conoce MailKit: para cambiar de proveedor
/// (SendGrid, Amazon SES…) basta con crear otro adaptador que implemente la misma interfaz.
///
///   Cliente  → NotificacionCorreoService (decide QUÉ se envía)
///   Target   → IEnviadorCorreo           (lo que la aplicación espera)
///   Adapter  → MailKitAdapter            (esta clase: traduce las llamadas)
///   Adaptee  → MailKit                   (la librería con una API distinta)
///
/// Patrón Singleton: no guarda estado (crea un SmtpClient nuevo en cada envío), así que se
/// registra con AddSingleton y toda la aplicación comparte una sola instancia.
/// </summary>
public class MailKitAdapter : IEnviadorCorreo
{
    private const int TiempoEsperaMs = 15000;   // evita que la petición quede colgada si Gmail no responde

    private readonly CorreoOptions _opciones;
    private readonly ILogger<MailKitAdapter> _logger;

    public MailKitAdapter(IOptions<CorreoOptions> opciones, ILogger<MailKitAdapter> logger)
    {
        _opciones = opciones.Value;
        _logger = logger;
    }

    public async Task<int> EnviarAsync(IEnumerable<string> destinatarios, string asunto, string html, string texto)
    {
        if (!_opciones.EstaConfigurado)
        {
            _logger.LogWarning("Correo no configurado (sección '{Seccion}'): no se envió \"{Asunto}\".",
                CorreoOptions.Seccion, asunto);
            return 0;
        }

        // Traducción 1: texto → MailboxAddress (solo direcciones válidas y sin repetir)
        var direcciones = new List<MailboxAddress>();
        foreach (var correo in destinatarios.Select(c => c?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(correo) && MailboxAddress.TryParse(correo, out var direccion))
                direcciones.Add(direccion);
        }

        if (direcciones.Count == 0)
        {
            _logger.LogWarning("No hay destinatarios con correo válido: no se envió \"{Asunto}\".", asunto);
            return 0;
        }

        // Traducción 2: asunto + contenido → MimeMessage
        var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress(_opciones.NombreRemitente, _opciones.Usuario));
        mensaje.To.Add(new MailboxAddress(_opciones.NombreRemitente, _opciones.Usuario)); // copia para el sistema
        mensaje.Bcc.AddRange(direcciones);                                                 // destinatarios en copia oculta
        mensaje.Subject = asunto;
        mensaje.Body = new BodyBuilder { HtmlBody = html, TextBody = texto }.ToMessageBody();

        // Traducción 3: "enviar" → conectar, autenticar, enviar y desconectar por SMTP
        using var smtp = new SmtpClient
        {
            Timeout = TiempoEsperaMs,
            // En macOS la consulta de revocación (CRL/OCSP) falla con "incomplete certificate revocation check".
            // El certificado se sigue validando (cadena de confianza, vigencia y nombre del servidor).
            CheckCertificateRevocation = false
        };
        try
        {
            var seguridad = _opciones.Puerto == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await smtp.ConnectAsync(_opciones.Host, _opciones.Puerto, seguridad);
            // Gmail muestra la contraseña de aplicación con espacios: se quitan antes de autenticar
            await smtp.AuthenticateAsync(_opciones.Usuario, _opciones.Password.Replace(" ", string.Empty));
            await smtp.SendAsync(mensaje);
            await smtp.DisconnectAsync(true);
            return direcciones.Count;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo enviar el correo \"{Asunto}\".", asunto);
            return 0;
        }
    }
}
