namespace Condominio360.Services;

/// <summary>
/// Patrón Adapter — interfaz objetivo (Target).
/// Es lo que la aplicación espera para enviar un correo, expresado con tipos simples
/// (texto) y sin ninguna dependencia de una librería externa.
/// La implementa <see cref="MailKitAdapter"/>.
/// </summary>
public interface IEnviadorCorreo
{
    /// <summary>
    /// Envía el mensaje a los destinatarios (en copia oculta).
    /// Devuelve cuántos destinatarios válidos lo recibieron; 0 si no se envió.
    /// </summary>
    Task<int> EnviarAsync(IEnumerable<string> destinatarios, string asunto, string html, string texto);
}
