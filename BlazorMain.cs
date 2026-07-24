using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

// Linked (not copied) into both Net10 and Net11.

var host = WebAssemblyHostBuilder.CreateDefault(args).Build();
var js = (IJSInProcessRuntime) host.Services.GetRequiredService<IJSRuntime>();

var roslyn = typeof(Workspace).Assembly.GetName().Version;
var framework = RuntimeInformation.FrameworkDescription;

Console.WriteLine($"[repro] Roslyn {roslyn} on {framework}: calling AdhocWorkspace.AddProject");
Report($"Roslyn {roslyn}\n{framework}\n\nCalling AdhocWorkspace.AddProject...", null);

try
{
    var count = WorkspaceProbe.Run();
    Console.WriteLine($"[repro] ok: {count} project(s) in solution");
    Report($"OK — AddProject succeeded, {count} project in the solution.\n\nRoslyn {roslyn}\n{framework}", true);
}
catch (Exception exception)
{
    Console.WriteLine($"[repro] threw: {exception}");
    Report($"{exception.GetType().Name}: {exception.Message}\n\nRoslyn {roslyn}\n{framework}", false);
}

void Report(string text, bool? ok) => js.InvokeVoid("reproStatus", text, ok);

await host.RunAsync();
