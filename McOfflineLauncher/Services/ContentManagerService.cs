using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public sealed record ContentImportResult(int ImportedCount, List<string> SkippedMessages);

public sealed partial class ContentManagerService
{
    private const string DisabledSuffix = ".disabled";

    [GeneratedRegex(@"§.", RegexOptions.CultureInvariant)]
    private static partial Regex MinecraftColorCodeRegex();

    [GeneratedRegex(@"^\s*displayName\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TomlDisplayNameRegex();

    [GeneratedRegex(@"^\s*version\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TomlVersionRegex();

    [GeneratedRegex(@"^\s*modId\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TomlModIdRegex();

    [GeneratedRegex(@"^\s*logoFile\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TomlLogoFileRegex();

    [GeneratedRegex(@"^\s*description\s*=\s*(?:'''([\s\S]*?)'''|""""""([\s\S]*?)""""""|""([^""\r\n]+)"")", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex TomlDescriptionRegex();

    /// <summary>
    /// Collects normalized mod IDs (from fabric.mod.json / mods.toml / mcmod.info) and filenames
    /// for all enabled mods in <paramref name="modsDirectory"/> so dependency resolution can detect
    /// already-installed dependencies reliably even when filenames differ across versions.
    /// </summary>
    public static HashSet<string> CollectInstalledModIdentifiers(string? modsDirectory)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(modsDirectory) || !Directory.Exists(modsDirectory))
        {
            return ids;
        }

        try
        {
            foreach (string filePath in Directory.EnumerateFiles(modsDirectory, "*.jar"))
            {
                string fileName = Path.GetFileName(filePath);
                ids.Add(fileName);
                ids.Add(NormalizeToken(Path.GetFileNameWithoutExtension(fileName)));

                try
                {
                    using var zip = ZipFile.OpenRead(filePath);

                    // 1. Fabric / Quilt: fabric.mod.json or quilt.mod.json
                    var fabricEntry = zip.GetEntry("fabric.mod.json");
                    if (fabricEntry is not null && fabricEntry.Length < 512 * 1024)
                    {
                        using var doc = JsonDocument.Parse(ReadEntryText(fabricEntry), new JsonDocumentOptions
                        {
                            CommentHandling = JsonCommentHandling.Skip,
                            AllowTrailingCommas = true
                        });
                        var root = doc.RootElement;
                        AddJsonStringIfPresent(root, "id", ids);
                        AddJsonStringIfPresent(root, "name", ids);
                        if (root.TryGetProperty("provides", out var providesProp) && providesProp.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var elem in providesProp.EnumerateArray())
                            {
                                if (elem.ValueKind == JsonValueKind.String)
                                {
                                    AddNormalizedIdentifier(elem.GetString(), ids);
                                }
                            }
                        }
                        continue;
                    }

                    // 2. NeoForge / Forge 1.13+: META-INF/neoforge.mods.toml or META-INF/mods.toml
                    var tomlEntry = zip.GetEntry("META-INF/neoforge.mods.toml") ?? zip.GetEntry("META-INF/mods.toml");
                    if (tomlEntry is not null && tomlEntry.Length < 256 * 1024)
                    {
                        string toml = ReadEntryText(tomlEntry);
                        foreach (Match m in TomlModIdRegex().Matches(toml))
                        {
                            AddNormalizedIdentifier(m.Groups[1].Value, ids);
                        }
                        foreach (Match m in TomlDisplayNameRegex().Matches(toml))
                        {
                            AddNormalizedIdentifier(m.Groups[1].Value, ids);
                        }
                        continue;
                    }

                    // 3. Legacy Forge: mcmod.info
                    var mcmodEntry = zip.GetEntry("mcmod.info");
                    if (mcmodEntry is not null && mcmodEntry.Length < 256 * 1024)
                    {
                        using var doc = JsonDocument.Parse(ReadEntryText(mcmodEntry), new JsonDocumentOptions
                        {
                            CommentHandling = JsonCommentHandling.Skip,
                            AllowTrailingCommas = true
                        });
                        JsonElement arr = doc.RootElement;
                        if (arr.ValueKind == JsonValueKind.Object && arr.TryGetProperty("modList", out var listProp))
                        {
                            arr = listProp;
                        }
                        if (arr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var mod in arr.EnumerateArray())
                            {
                                if (mod.ValueKind == JsonValueKind.Object)
                                {
                                    AddJsonStringIfPresent(mod, "modid", ids);
                                    AddJsonStringIfPresent(mod, "name", ids);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore unreadable jar archives
                }
            }
        }
        catch
        {
        }

        return ids;
    }

    internal static string NormalizeToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }
        return sb.ToString();
    }

    private static void AddJsonStringIfPresent(JsonElement obj, string propName, HashSet<string> ids)
    {
        if (obj.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            AddNormalizedIdentifier(prop.GetString(), ids);
        }
    }

    private static void AddNormalizedIdentifier(string? value, HashSet<string> ids)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        string trimmed = value.Trim();
        ids.Add(trimmed);
        string norm = NormalizeToken(trimmed);
        if (norm.Length >= 3)
        {
            ids.Add(norm);
        }
    }

    public static string GetGameDirectory(string minecraftDirectory, string? versionName, bool versionIsolation)
    {
        if (string.IsNullOrWhiteSpace(minecraftDirectory))
        {
            return string.Empty;
        }

        if (versionIsolation && !string.IsNullOrWhiteSpace(versionName))
        {
            return Path.Combine(minecraftDirectory, "versions", versionName);
        }

        return minecraftDirectory;
    }

    public static string GetCategorySubfolderName(ContentCategory category) => category switch
    {
        ContentCategory.Mods => "mods",
        ContentCategory.ResourcePacks => "resourcepacks",
        ContentCategory.ShaderPacks => "shaderpacks",
        _ => "mods"
    };

    public static string GetCategoryDirectory(
        string minecraftDirectory,
        string? versionName,
        bool versionIsolation,
        ContentCategory category)
    {
        string gameDir = GetGameDirectory(minecraftDirectory, versionName, versionIsolation);
        return string.IsNullOrWhiteSpace(gameDir)
            ? string.Empty
            : Path.Combine(gameDir, GetCategorySubfolderName(category));
    }

    public static string GetExpectedExtension(ContentCategory category) =>
        category == ContentCategory.Mods ? ".jar" : ".zip";

    public List<ContentItem> Scan(string categoryDirectory, ContentCategory category)
    {
        var items = new List<ContentItem>();
        if (string.IsNullOrWhiteSpace(categoryDirectory) || !Directory.Exists(categoryDirectory))
        {
            return items;
        }

        string expectedExt = GetExpectedExtension(category);
        string disabledExt = expectedExt + DisabledSuffix;

        try
        {
            foreach (string filePath in Directory.EnumerateFiles(categoryDirectory))
            {
                string fileName = Path.GetFileName(filePath);
                bool isEnabled;

                if (fileName.EndsWith(expectedExt, StringComparison.OrdinalIgnoreCase))
                {
                    isEnabled = true;
                }
                else if (fileName.EndsWith(disabledExt, StringComparison.OrdinalIgnoreCase))
                {
                    isEnabled = false;
                }
                else
                {
                    continue;
                }

                long size = 0;
                try { size = new FileInfo(filePath).Length; } catch { }

                string baseName = isEnabled
                    ? fileName[..^expectedExt.Length]
                    : fileName[..^disabledExt.Length];

                var item = new ContentItem
                {
                    Category = category,
                    FullPath = filePath,
                    FileName = fileName,
                    DisplayName = baseName,
                    IsEnabled = isEnabled,
                    CanToggle = true,
                    IsDirectory = false,
                    SizeBytes = size
                };

                TryReadArchiveMetadata(filePath, category, item);
                items.Add(item);
            }

            // Resource packs and shader packs can also be unpacked directories
            if (category is ContentCategory.ResourcePacks or ContentCategory.ShaderPacks)
            {
                foreach (string dirPath in Directory.EnumerateDirectories(categoryDirectory))
                {
                    string dirName = Path.GetFileName(dirPath);
                    if (string.IsNullOrWhiteSpace(dirName) || dirName.StartsWith('.'))
                    {
                        continue;
                    }

                    var item = new ContentItem
                    {
                        Category = category,
                        FullPath = dirPath,
                        FileName = dirName,
                        DisplayName = dirName,
                        IsEnabled = true,
                        CanToggle = false,
                        IsDirectory = true
                    };

                    if (category == ContentCategory.ResourcePacks)
                    {
                        string mcmeta = Path.Combine(dirPath, "pack.mcmeta");
                        if (File.Exists(mcmeta))
                        {
                            try
                            {
                                item.Description = ParsePackMcmetaDescription(File.ReadAllText(mcmeta));
                            }
                            catch { }
                        }

                        string packPng = Path.Combine(dirPath, "pack.png");
                        if (File.Exists(packPng))
                        {
                            try
                            {
                                var info = new FileInfo(packPng);
                                if (info.Length is > 0 and <= 512 * 1024)
                                {
                                    item.IconBytes = File.ReadAllBytes(packPng);
                                }
                            }
                            catch { }
                        }
                    }

                    items.Add(item);
                }
            }
        }
        catch
        {
            // Ignore transient directory enumeration failures
        }

        return items
            .OrderByDescending(i => i.IsEnabled)
            .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => i.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public ContentItem SetEnabled(ContentItem item, bool enable)
    {
        if (!item.CanToggle || item.IsDirectory)
        {
            throw new InvalidOperationException("文件夹格式不支持通过后缀启用或禁用。");
        }

        if (item.IsEnabled == enable)
        {
            return item;
        }

        if (!File.Exists(item.FullPath))
        {
            throw new FileNotFoundException($"未找到目标文件：{item.FullPath}", item.FullPath);
        }

        string dir = Path.GetDirectoryName(item.FullPath)
            ?? throw new InvalidOperationException("无法解析文件目录。");

        string newFileName;
        if (enable)
        {
            if (!item.FileName.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
            newFileName = item.FileName[..^DisabledSuffix.Length];
        }
        else
        {
            newFileName = item.FileName + DisabledSuffix;
        }

        string targetPath = Path.Combine(dir, newFileName);
        if (File.Exists(targetPath))
        {
            throw new IOException($"目标文件已存在，无法切换状态：{newFileName}");
        }

        try
        {
            File.Move(item.FullPath, targetPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"切换状态失败，文件可能正被游戏占用：{ex.Message}", ex);
        }

        item.FullPath = targetPath;
        item.FileName = newFileName;
        item.IsEnabled = enable;
        return item;
    }

    public ContentImportResult ImportFiles(
        IEnumerable<string> sourcePaths,
        string categoryDirectory,
        ContentCategory category)
    {
        if (string.IsNullOrWhiteSpace(categoryDirectory))
        {
            throw new InvalidOperationException("目标目录无效，请先选择有效的 .minecraft 目录与版本。");
        }

        Directory.CreateDirectory(categoryDirectory);
        string expectedExt = GetExpectedExtension(category);
        string disabledExt = expectedExt + DisabledSuffix;

        int imported = 0;
        var skipped = new List<string>();

        foreach (string src in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(src) || !File.Exists(src))
            {
                continue;
            }

            string fileName = Path.GetFileName(src);
            bool validExt = fileName.EndsWith(expectedExt, StringComparison.OrdinalIgnoreCase) ||
                            fileName.EndsWith(disabledExt, StringComparison.OrdinalIgnoreCase);

            if (!validExt)
            {
                skipped.Add($"{fileName}（仅支持 {expectedExt} 文件）");
                continue;
            }

            string dst = Path.Combine(categoryDirectory, fileName);
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add($"{fileName}（已在目标目录中）");
                continue;
            }

            try
            {
                File.Copy(src, dst, overwrite: true);
                imported++;
            }
            catch (Exception ex)
            {
                skipped.Add($"{fileName}（复制失败：{ex.Message}）");
            }
        }

        return new ContentImportResult(imported, skipped);
    }

    public void Delete(ContentItem item)
    {
        try
        {
            if (item.IsDirectory)
            {
                if (Directory.Exists(item.FullPath))
                {
                    Directory.Delete(item.FullPath, recursive: true);
                }
            }
            else if (File.Exists(item.FullPath))
            {
                File.Delete(item.FullPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"删除失败，文件可能正被游戏或其他程序占用：{ex.Message}", ex);
        }
    }

    private static void TryReadArchiveMetadata(string archivePath, ContentCategory category, ContentItem item)
    {
        try
        {
            using var zip = ZipFile.OpenRead(archivePath);
            if (category == ContentCategory.Mods)
            {
                // 1. Fabric / Quilt: fabric.mod.json
                var fabricEntry = zip.GetEntry("fabric.mod.json");
                if (fabricEntry is not null && fabricEntry.Length < 512 * 1024)
                {
                    item.LoaderTag = zip.GetEntry("quilt.mod.json") is not null ? "Quilt" : "Fabric";
                    string json = ReadEntryText(fabricEntry);
                    using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                    var root = doc.RootElement;
                    if (root.TryGetProperty("name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String)
                    {
                        string? name = nameProp.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            item.DisplayName = name;
                        }
                    }
                    if (root.TryGetProperty("version", out var verProp) && verProp.ValueKind == JsonValueKind.String)
                    {
                        string? ver = verProp.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(ver) && !ver.Contains("${"))
                        {
                            item.Version = ver;
                        }
                    }
                    if (root.TryGetProperty("description", out var descProp) && descProp.ValueKind == JsonValueKind.String)
                    {
                        item.Description = CleanSingleLineDescription(descProp.GetString());
                    }
                    if (root.TryGetProperty("icon", out var iconProp))
                    {
                        string? iconPath = null;
                        if (iconProp.ValueKind == JsonValueKind.String)
                        {
                            iconPath = iconProp.GetString();
                        }
                        else if (iconProp.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var prop in iconProp.EnumerateObject())
                            {
                                if (prop.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                                {
                                    iconPath = prop.Value.GetString();
                                    if (prop.Name is "64" or "128")
                                    {
                                        break;
                                    }
                                }
                            }
                        }

                        item.IconBytes = TryReadZipEntryBytes(zip, iconPath);
                    }
                    return;
                }

                // 2. NeoForge / Forge 1.13+: META-INF/neoforge.mods.toml or META-INF/mods.toml
                var neoEntry = zip.GetEntry("META-INF/neoforge.mods.toml");
                var tomlEntry = neoEntry ?? zip.GetEntry("META-INF/mods.toml");
                if (tomlEntry is not null && tomlEntry.Length < 256 * 1024)
                {
                    item.LoaderTag = neoEntry is not null ? "NeoForge" : "Forge";
                    string toml = ReadEntryText(tomlEntry);
                    var nameMatch = TomlDisplayNameRegex().Match(toml);
                    if (nameMatch.Success && !string.IsNullOrWhiteSpace(nameMatch.Groups[1].Value))
                    {
                        item.DisplayName = nameMatch.Groups[1].Value.Trim();
                    }

                    var verMatch = TomlVersionRegex().Match(toml);
                    if (verMatch.Success)
                    {
                        string ver = verMatch.Groups[1].Value.Trim();
                        if (!string.IsNullOrWhiteSpace(ver) && !ver.Contains("${"))
                        {
                            item.Version = ver;
                        }
                    }

                    var descMatch = TomlDescriptionRegex().Match(toml);
                    if (descMatch.Success)
                    {
                        string rawDesc = descMatch.Groups[1].Success ? descMatch.Groups[1].Value
                            : descMatch.Groups[2].Success ? descMatch.Groups[2].Value
                            : descMatch.Groups[3].Value;
                        item.Description = CleanSingleLineDescription(rawDesc);
                    }

                    var logoMatch = TomlLogoFileRegex().Match(toml);
                    if (logoMatch.Success)
                    {
                        item.IconBytes = TryReadZipEntryBytes(zip, logoMatch.Groups[1].Value);
                    }
                    return;
                }

                // 3. Legacy Forge: mcmod.info
                var mcmodEntry = zip.GetEntry("mcmod.info");
                if (mcmodEntry is not null && mcmodEntry.Length < 256 * 1024)
                {
                    item.LoaderTag = "Forge";
                    string json = ReadEntryText(mcmodEntry);
                    using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                    JsonElement firstMod = doc.RootElement;
                    if (firstMod.ValueKind == JsonValueKind.Array && firstMod.GetArrayLength() > 0)
                    {
                        firstMod = firstMod[0];
                    }
                    else if (firstMod.ValueKind == JsonValueKind.Object &&
                             firstMod.TryGetProperty("modList", out var listProp) &&
                             listProp.ValueKind == JsonValueKind.Array &&
                             listProp.GetArrayLength() > 0)
                    {
                        firstMod = listProp[0];
                    }

                    if (firstMod.ValueKind == JsonValueKind.Object)
                    {
                        if (firstMod.TryGetProperty("name", out var nProp) && nProp.ValueKind == JsonValueKind.String)
                        {
                            string? name = nProp.GetString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(name))
                            {
                                item.DisplayName = name;
                            }
                        }
                        if (firstMod.TryGetProperty("version", out var vProp) && vProp.ValueKind == JsonValueKind.String)
                        {
                            string? ver = vProp.GetString()?.Trim();
                            if (!string.IsNullOrWhiteSpace(ver) && !ver.Contains("${"))
                            {
                                item.Version = ver;
                            }
                        }
                        if (firstMod.TryGetProperty("description", out var dProp) && dProp.ValueKind == JsonValueKind.String)
                        {
                            item.Description = CleanSingleLineDescription(dProp.GetString());
                        }
                        if (firstMod.TryGetProperty("logoFile", out var lProp) && lProp.ValueKind == JsonValueKind.String)
                        {
                            item.IconBytes = TryReadZipEntryBytes(zip, lProp.GetString());
                        }
                    }
                }
            }
            else if (category == ContentCategory.ResourcePacks)
            {
                var mcmetaEntry = zip.GetEntry("pack.mcmeta");
                if (mcmetaEntry is not null && mcmetaEntry.Length < 128 * 1024)
                {
                    item.Description = ParsePackMcmetaDescription(ReadEntryText(mcmetaEntry));
                }

                item.IconBytes = TryReadZipEntryBytes(zip, "pack.png");
            }
        }
        catch
        {
            // Keep filename fallback if archive metadata cannot be read
        }
    }

    private static byte[]? TryReadZipEntryBytes(ZipArchive zip, string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return null;
        }

        string normalized = rawPath.Trim().Replace('\\', '/').TrimStart('/');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var entry = zip.GetEntry(normalized)
            ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, normalized, StringComparison.OrdinalIgnoreCase));
        if (entry is null || entry.Length is <= 0 or > 512 * 1024)
        {
            return null;
        }

        try
        {
            using var stream = entry.Open();
            using var ms = new MemoryStream((int)entry.Length);
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static string CleanSingleLineDescription(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string cleaned = MinecraftColorCodeRegex().Replace(raw, string.Empty)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();

        while (cleaned.Contains("  ", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);
        }

        return cleaned.Length > 100 ? cleaned[..100] + "..." : cleaned;
    }

    internal static string ParsePackMcmetaDescription(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (doc.RootElement.TryGetProperty("pack", out var packElem) &&
                packElem.TryGetProperty("description", out var descElem))
            {
                string raw = descElem.ValueKind switch
                {
                    JsonValueKind.String => descElem.GetString() ?? string.Empty,
                    JsonValueKind.Object when descElem.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String
                        => t.GetString() ?? string.Empty,
                    _ => string.Empty
                };

                string cleaned = MinecraftColorCodeRegex().Replace(raw, string.Empty)
                    .Replace('\r', ' ')
                    .Replace('\n', ' ')
                    .Trim();

                return cleaned.Length > 80 ? cleaned[..80] + "..." : cleaned;
            }
        }
        catch
        {
        }

        return string.Empty;
    }

    private static string ReadEntryText(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
