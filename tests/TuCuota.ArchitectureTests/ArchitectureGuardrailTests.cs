using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TuCuota.ArchitectureTests;

public sealed partial class ArchitectureGuardrailTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    private static readonly string[] ExpectedModules =
    [
        "Access",
        "Billing",
        "Commercial",
        "Notifications",
        "Payments",
        "Reconciliation",
        "Refunds",
        "Reporting",
        "Sports"
    ];

    [Fact]
    public void SolutionContainsExactlyTheApprovedModules()
    {
        var actualModules = ProjectFiles(Path.Combine(RepositoryRoot, "src", "Modules"))
            .Select(Path.GetFileNameWithoutExtension)
            .Select(name => name!["TuCuota.Modules.".Length..])
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedModules.Order(StringComparer.Ordinal), actualModules);
    }

    [Fact]
    public void ProjectReferencesRespectCompositionRootsAndModuleBoundaries()
    {
        var violations = new List<string>();

        foreach (var projectPath in SourceProjects())
        {
            var source = Path.GetFileNameWithoutExtension(projectPath)!;

            foreach (var target in ProjectReferences(projectPath))
            {
                var allowed = source switch
                {
                    "TuCuota.Api" or "TuCuota.Worker" =>
                        target == "TuCuota.BuildingBlocks" || target.StartsWith("TuCuota.Modules.", StringComparison.Ordinal),
                    "TuCuota.BuildingBlocks" => false,
                    _ when source.StartsWith("TuCuota.Modules.", StringComparison.Ordinal) =>
                        target == "TuCuota.BuildingBlocks",
                    _ => false
                };

                if (!allowed)
                {
                    violations.Add($"{source} -> {target}");
                }
            }
        }

        Assert.True(violations.Count == 0, $"Referencias de proyecto no autorizadas:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void SourceProjectReferencesAreAcyclic()
    {
        var graph = SourceProjects().ToDictionary(
            path => Path.GetFileNameWithoutExtension(path)!,
            ProjectReferences,
            StringComparer.Ordinal);

        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var path = new Stack<string>();

        foreach (var project in graph.Keys)
        {
            Visit(project);
        }

        void Visit(string project)
        {
            if (visited.Contains(project))
            {
                return;
            }

            if (!visiting.Add(project))
            {
                var cycle = path.Reverse().Append(project);
                Assert.Fail($"Referencia circular detectada: {string.Join(" -> ", cycle)}");
            }

            path.Push(project);

            foreach (var dependency in graph.GetValueOrDefault(project, []))
            {
                if (graph.ContainsKey(dependency))
                {
                    Visit(dependency);
                }
            }

            path.Pop();
            visiting.Remove(project);
            visited.Add(project);
        }
    }

    [Fact]
    public void NamespacesRemainOwnedByTheirProject()
    {
        var violations = new List<string>();

        foreach (var projectPath in SourceProjects())
        {
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var expectedNamespace = Path.GetFileNameWithoutExtension(projectPath)!;

            foreach (var sourcePath in SourceFiles(projectDirectory))
            {
                var match = NamespaceRegex().Match(File.ReadAllText(sourcePath));

                if (match.Success && !IsOwnedNamespace(match.Groups[1].Value, expectedNamespace))
                {
                    violations.Add($"{Relative(sourcePath)} declara {match.Groups[1].Value}; se esperaba {expectedNamespace}");
                }
            }
        }

        Assert.True(violations.Count == 0, $"Namespaces fuera de su assembly propietario:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void ModulesDoNotConsumeAnotherModulesNamespace()
    {
        var violations = new List<string>();

        foreach (var projectPath in ModuleProjects())
        {
            var ownNamespace = Path.GetFileNameWithoutExtension(projectPath)!;
            var projectDirectory = Path.GetDirectoryName(projectPath)!;

            foreach (var sourcePath in SourceFiles(projectDirectory))
            {
                var source = File.ReadAllText(sourcePath);

                foreach (Match match in ModuleNamespaceRegex().Matches(source))
                {
                    var referencedNamespace = match.Groups[1].Value;

                    if (!IsOwnedNamespace(referencedNamespace, ownNamespace))
                    {
                        violations.Add($"{Relative(sourcePath)} consume {referencedNamespace}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, $"Accesos directos entre módulos:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    private static string[] SourceProjects() => ProjectFiles(Path.Combine(RepositoryRoot, "src")).ToArray();

    private static string[] ModuleProjects() => ProjectFiles(Path.Combine(RepositoryRoot, "src", "Modules")).ToArray();

    private static IEnumerable<string> ProjectFiles(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.TryPop(out var directory))
        {
            foreach (var projectPath in Directory.EnumerateFiles(directory, "*.csproj", SearchOption.TopDirectoryOnly))
            {
                yield return projectPath;
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                if (Path.GetFileName(child) is not ("bin" or "obj"))
                {
                    pending.Push(child);
                }
            }
        }
    }

    private static string[] ProjectReferences(string projectPath)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath)!;

        return XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(element => element.Attribute("Include")?.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => NormalizeProjectReferencePath(value!))
            .Select(value => Path.GetFullPath(value, projectDirectory))
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null)
            .Cast<string>()
            .ToArray();
    }

    private static string NormalizeProjectReferencePath(string value) =>
        value.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);

    private static bool IsOwnedNamespace(string candidate, string owner) =>
        candidate.Equals(owner, StringComparison.Ordinal) || candidate.StartsWith($"{owner}.", StringComparison.Ordinal);

    private static IEnumerable<string> SourceFiles(string projectDirectory)
    {
        var pending = new Stack<string>();
        pending.Push(projectDirectory);

        while (pending.TryPop(out var directory))
        {
            foreach (var sourcePath in Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly))
            {
                yield return sourcePath;
            }

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(child);

                if (name is not ("bin" or "obj" or "Migrations"))
                {
                    pending.Push(child);
                }
            }
        }
    }

    private static string Relative(string path) => Path.GetRelativePath(RepositoryRoot, path);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TuCuota.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    [GeneratedRegex(@"\bnamespace\s+([A-Za-z_][A-Za-z0-9_.]*)", RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceRegex();

    [GeneratedRegex(@"\b(TuCuota\.Modules\.[A-Za-z_][A-Za-z0-9_.]*)", RegexOptions.CultureInvariant)]
    private static partial Regex ModuleNamespaceRegex();
}
