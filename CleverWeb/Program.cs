using CleverWeb.Data;
using CleverWeb.Features.Auth.Services;
using CleverWeb.Features.Caixa.Services;
using CleverWeb.Features.Contribuicao.Services;
using CleverWeb.Features.Despesa.Services;
using CleverWeb.Features.Membro.Services;
using CleverWeb.Features.Membro.Validators;
using CleverWeb.Features.Users.Services;
using CleverWeb.Infrastructure.ViewLocation;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(
        new DirectoryInfo(builder.Configuration["DataProtection:KeysPath"] ?? "/var/lib/cleverweb/keys"))
    .SetApplicationName("CleverWeb");
var cultureInfo = new CultureInfo("pt-BR");
cultureInfo.NumberFormat.CurrencySymbol = "R$";

CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CleverWeb.Infrastructure.Tenant.ITenantAccessor, CleverWeb.Infrastructure.Tenant.TenantAccessor>();

builder.Services.AddDbContext<CleverDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection"))
);

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

builder.Services.AddAutoMapper(typeof(Program));

builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<MembroValidator>();

builder.Services.AddControllersWithViews()
    .AddRazorOptions(options =>
    {
        options.ViewLocationExpanders.Add(new FeatureViewLocationExpander());
    });

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnValidatePrincipal = async context =>
        {
            var auth = context.HttpContext.RequestServices.GetRequiredService<AuthService>();
            if (!await auth.SessaoValida(context.Principal))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
            }
        };
    });

// adicionar session
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ContribuicaoService>();
builder.Services.AddScoped<DespesaService>();
builder.Services.AddScoped<RecorrenciaDespesaService>();
builder.Services.AddScoped<ImportacaoMembrosService>();
builder.Services.AddScoped<CaixaService>();
builder.Services.AddHostedService<RecorrenciaDespesaJob>();


var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CleverDbContext>();
    await db.Database.MigrateAsync();
    await AdministradorInicial.ConfigurarAsync(db, scope.ServiceProvider.GetRequiredService<DbContextOptions<CleverDbContext>>(), app.Configuration);
}
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor |
                       ForwardedHeaders.XForwardedProto
});
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseSession();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();
