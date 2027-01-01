using System.IO;
using System.Text.Json;

namespace Sheepshead.App;

/// <summary>Settings saved under a name.</summary>
public sealed record Configuration(string Name, AppSettings Settings)
{
    public override string ToString() => Name; // read out by screen readers
}

/// <summary>The named settings, kept in a file, in order of name.</summary>
public sealed class Configurations
{
    public const int MaxName = 40;
    private readonly string path;
    private List<Configuration> items = [];

    public Configurations(string path)
    {
        this.path = path;
        if (!File.Exists(path)) return;
        try
        {
            var read = JsonSerializer.Deserialize<List<Configuration?>>(File.ReadAllText(path), AppSettings.Json) ?? [];
            items = Sorted(read.OfType<Configuration>().Where(c => !string.IsNullOrWhiteSpace(c.Name) && c.Settings is not null)
                .Select(c => c with { Settings = c.Settings.Cleaned() }).DistinctBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase));
        }
        catch (JsonException) { File.Copy(path, path + ".damaged", true); } // kept aside, because saving writes the file anew
    }

    public IReadOnlyList<Configuration> Items => items;

    public Configuration? Find(string name) => items.Find(c => Same(c.Name, name));

    /// <summary>The configuration with these settings, if there is one.</summary>
    public Configuration? Matching(AppSettings settings) => items.Find(c => Text(c.Settings) == Text(settings));

    /// <summary>Saves under a name, replacing what had that name.</summary>
    public void Save(string name, AppSettings settings) => Write(Sorted(items.Where(c => !Same(c.Name, name)).Append(new(name, settings))));

    public void Delete(string name) => Write([.. items.Where(c => !Same(c.Name, name))]);

    private void Write(List<Configuration> next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(next, AppSettings.Json));
        File.Move(path + ".new", path, true);
        items = next;
    }

    // How many hands to keep is not part of a configuration: recalling one must not delete hands. Nor is the side panel, which has its own button.
    private static string Text(AppSettings s) => JsonSerializer.Serialize(s with { KeepDeals = 0, PinDetails = true }, AppSettings.Json);
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
    private static List<Configuration> Sorted(IEnumerable<Configuration> all) => [.. all.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)];
}
