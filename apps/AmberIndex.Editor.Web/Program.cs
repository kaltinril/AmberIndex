using System.Threading.Tasks;
using AmberIndex.Editor.Web;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using TextCopy;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The browser clipboard is only reachable through JavaScript; Gum's text boxes copy and paste through TextCopy.
builder.Services.InjectClipboard();
var host = builder.Build();
Gum.Clipboard.ClipboardImplementation.InjectedClipboard = host.Services.GetRequiredService<IClipboard>();

await host.RunAsync().ConfigureAwait(false);
