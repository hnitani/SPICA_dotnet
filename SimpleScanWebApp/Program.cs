using System.Text;
using Microsoft.AspNetCore.Components.Server.Circuits;
using SimpleScanApp;
using SimpleScanWebApp.Components;
using SimpleScanWebApp.Services;

var builder = WebApplication.CreateBuilder(args);

// 発行せずに dotnet run で Development 以外として起動しても、画面のスクリプトとスタイルを配信できるようにする。
builder.WebHost.UseStaticWebAssets();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// 装置と操作権はサーバーに 1 組、利用者はブラウザのタブ(回線)ごと。
builder.Services.AddSingleton<ControlLock>();
builder.Services.AddSingleton<ScanStation>();
builder.Services.AddScoped<UserSession>();
builder.Services.AddScoped<CircuitHandler, ReleaseControlCircuitHandler>();

var app = builder.Build();

// 所内 LAN で HTTP を使うため、HTTPS へのリダイレクトはしない。
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();

// スキャン結果の CSV は、モニタリングだけの利用者もダウンロードできる。
app.MapGet("/scan.csv", (ScanStation station) =>
{
    var results = station.Results;
    if (results.Count == 0) return Results.NotFound("No scan results.");

    using var writer = new StringWriter { NewLine = "\r\n" };
    ScanCsv.Write(writer, results);
    return Results.File(Encoding.UTF8.GetBytes(writer.ToString()), "text/csv", ScanCsv.DefaultFileName(results[0].Timestamp.LocalDateTime));
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
