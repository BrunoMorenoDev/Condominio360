using System.Globalization;
using Condominio360.Data;
using Condominio360.Models;
using Condominio360.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- Configuración local (NO se sube a Git) ----------
// appsettings.Local.json guarda la cadena de conexión real de Supabase.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// ---------- MVC ----------
builder.Services.AddControllersWithViews(options =>
{
    // Solo se validan como obligatorias las propiedades marcadas con [Required]
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});

// ---------- Base de datos (EF Core + PostgreSQL en Supabase) ----------
var cadenaConexion = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(cadenaConexion) || cadenaConexion.Contains("<CONTRASENA>"))
{
    throw new InvalidOperationException(
        "Falta la cadena de conexión a Supabase. Copie appsettings.Local.example.json como " +
        "appsettings.Local.json y complete 'ConnectionStrings:DefaultConnection'.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(cadenaConexion));

// ---------- Servicios del Core ----------
// Scoped (una instancia por solicitud): usan AppDbContext, que también es Scoped.
builder.Services.AddScoped<CobranzaService>();
builder.Services.AddScoped<ReglasPago>();
builder.Services.AddScoped<ReservasService>();

// ---------- Patrón Singleton ----------
// Servicios SIN estado (no guardan datos entre solicitudes ni usan AppDbContext):
// el contenedor de dependencias crea UNA sola instancia y la comparte en toda la aplicación.
// CobranzaService, ReglasPago y ReservasService NO pueden ser Singleton porque dependen de AppDbContext.
builder.Services.AddSingleton<ComprobanteService>();

// ---------- Notificaciones por correo (MailKit + SMTP de Gmail) ----------
// Credenciales en appsettings.Local.json o en variables de entorno de Azure (Correo__Usuario, Correo__Password).
builder.Services.Configure<CorreoOptions>(builder.Configuration.GetSection(CorreoOptions.Seccion));
// Patrón Adapter: la aplicación usa IEnviadorCorreo; MailKitAdapter traduce el envío a la librería MailKit.
// Patrón Singleton: ninguno guarda estado (el adaptador crea un SmtpClient nuevo en cada envío).
builder.Services.AddSingleton<IEnviadorCorreo, MailKitAdapter>();
builder.Services.AddSingleton<NotificacionCorreoService>();

// ---------- Hash de contraseñas (PBKDF2 de ASP.NET Core Identity) ----------
builder.Services.AddScoped<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();

// ---------- Autenticación por cookie ----------
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";            // destino si no hay sesión
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
        options.Cookie.Name = "Condominio360.Auth";
        options.Cookie.HttpOnly = true;                   // no accesible desde JavaScript
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        // Usuario desactivado o con rol cambiado → la sesión se cierra en la siguiente solicitud
        options.Events.OnValidatePrincipal = ValidadorSesion.ValidarAsync;
    });

// ---------- Autorización: seguro por defecto ----------
// Toda URL exige usuario autenticado, salvo las marcadas con [AllowAnonymous].
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();

// ---------- Datos mínimos (roles y administrador) ----------
// Las tablas se crean con los scripts de la carpeta /database (Supabase).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();
    DbSeeder.Seed(db, hasher, app.Configuration);
}

// ---------- Pipeline HTTP ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

// Punto decimal y formato de moneda en USD (evita errores al ingresar 85.50)
var cultura = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(cultura),
    SupportedCultures = new List<CultureInfo> { cultura },
    SupportedUICultures = new List<CultureInfo> { cultura }
});

app.UseRouting();

app.UseAuthentication();   // 1. ¿Quién es el usuario? (lee la cookie)
app.UseAuthorization();    // 2. ¿Puede entrar a esta URL?

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
