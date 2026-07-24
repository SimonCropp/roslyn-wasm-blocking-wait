using Microsoft.CodeAnalysis;

// Linked (not copied) into both Net10 and Net11, so the code under test is byte-identical and the
// only difference between the two apps is the target framework.

static class WorkspaceProbe
{
    /// <summary>
    /// The entire repro: construct a Roslyn workspace and add one empty project. No compilation, no
    /// documents, no completion — AddProject alone is enough.
    ///
    /// AddProject reaches ProjectDependencyGraph.GetProjectsThatTransitivelyDependOnThisProject,
    /// which takes a blocking SemaphoreSlim.Wait via Roslyn.Utilities.SemaphoreSlimExtensions
    /// .DisposableWait. On single-threaded browser-wasm that throws from .NET 11 onwards.
    /// </summary>
    public static int Run()
    {
        var workspace = new AdhocWorkspace();

        var projectInfo = ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            name: "Probe",
            assemblyName: "Probe",
            language: LanguageNames.CSharp);

        workspace.AddProject(projectInfo);

        return workspace.CurrentSolution.ProjectIds.Count;
    }
}
