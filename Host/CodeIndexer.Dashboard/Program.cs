using CodeIndexer.Dashboard;
using CodeIndexer.Dashboard.Components;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5088");
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<DashboardStore>();
builder.Services.AddSingleton<WorkerController>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<WorkerController>());
var app = builder.Build();
app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();

namespace CodeIndexer.Dashboard
{
    public partial class Program;
}
