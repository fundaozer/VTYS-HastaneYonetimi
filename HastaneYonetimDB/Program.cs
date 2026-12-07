using HastaneYonetimDB.Data;
using HastaneYonetimDB.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

// Formlardan gelen sayılar (type="number") her zaman "2612.50" biçiminde gelir.
// Bilgisayar Türkçe ayarlıyken nokta binlik ayracı sayılıp 261250 okunmasın diye
// form okuma kültür bağımsız yapılır. Ekrandaki para ve tarih biçimleri ayrıca tr-TR ile yazılır.
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = new System.Globalization.CultureInfo("tr-TR");

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Meltem'in veritabanı: bağlantı cümlesi appsettings.json → ConnectionStrings:HastaneDB
builder.Services.AddDbContext<HastaneDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("HastaneDB")));
builder.Services.AddScoped<HastaneVeri>();

// Giriş kontrolü (veritabanı gelince burada DB'den okuyan sınıf kaydedilecek)
// Giriş KULLANICI tablosundan; güvenlik sorusu ve hesap kilidi GirisGuvenligi'nde
builder.Services.AddScoped<IKullaniciDogrulama, VeritabaniKullaniciDogrulama>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<GirisGuvenligi>();
// Kullanıcı bazlı tablo yetkileri (KULLANICI_YETKI)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<YetkiServisi>();

// Çerez tabanlı giriş
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/YetkiYok";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        // Her istekte: hesap pasife alındıysa ya da ilk kurulum bittiyse oturum kapanır
        o.Events.OnValidatePrincipal = async ctx =>
        {
            int.TryParse(ctx.Principal?.FindFirst("KullaniciID")?.Value, out var id);
            var db = ctx.HttpContext.RequestServices.GetRequiredService<HastaneDbContext>();
            bool gecerli = id == 0
                ? VeritabaniKullaniciDogrulama.KurulumModu(db)
                : db.Kullanicilar.Any(k => k.KullaniciID == id && k.AktifMi);
            if (!gecerli)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

// Varsayılan: her sayfa giriş ister ([AllowAnonymous] olanlar hariç)
builder.Services.AddAuthorization(o =>
{
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// CSS/JS/görseller girişsiz de açılmalı (yoksa login sayfası stilsiz görünür)
app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
