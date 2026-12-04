using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MoodTracker;
using MoodTracker.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

var supabase = new SupabaseOptions
{
    Url = builder.Configuration["Supabase:Url"] ?? string.Empty,
    AnonKey = builder.Configuration["Supabase:AnonKey"] ?? string.Empty
};
builder.Services.AddSingleton(supabase);
builder.Services.AddScoped<SupabaseAuthService>();
builder.Services.AddScoped<MoodDataService>();

await builder.Build().RunAsync();
