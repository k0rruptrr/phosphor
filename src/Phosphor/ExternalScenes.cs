using System.Reflection;
using System.Runtime.Loader;
using Phosphor.Core;

namespace Phosphor.App;

internal static class ExternalScenes
{
    private const string ApiKey = "Phosphor.SceneApi";
    private const string ApiVersion = "1";

    public static void Register(SceneRegistry registry, Log log)
    {
        string[] directories = Environment.GetEnvironmentVariable("PHOSPHOR_SCENES_DIR") is { Length: > 0 } path
            ? [path]
            : [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Phosphor", "scenes"),
               Path.Combine(AppContext.BaseDirectory, "scenes")];
        var files = directories.SelectMany(directory => FindPacks(directory, log))
            .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
            RegisterPack(registry, file, log);
    }

    private static string[] FindPacks(string directory, Log log)
    {
        try
        {
            var files = Directory.GetFiles(directory, "*.Scene.dll");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            return files;
        }
        catch (DirectoryNotFoundException) { return []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            log.Warn($"папка сцен '{directory}': {e.Message}");
            return [];
        }
    }

    private static void RegisterPack(SceneRegistry registry, string file, Log log)
    {
        var name = Path.GetFileName(file);
        Type[] types;
        try
        {
            // Загрузка из потока позволяет заменить DLL на диске, пока старая сцена играет.
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
            var version = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == ApiKey)?.Value;
            if (version != ApiVersion)
            {
                log.Warn($"пакет сцен {name}: ожидается API {ApiVersion}, найдено {version ?? "без версии"}");
                return;
            }
            types = Catalog.Discover<IScene>(assembly).ToArray();
        }
        catch (Exception e)
        {
            log.Warn($"пакет сцен {name}: {e.GetBaseException().Message}");
            return;
        }

        foreach (var type in types)
        {
            try
            {
                string id = GetId(type);
                if (string.IsNullOrWhiteSpace(id) || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                {
                    log.Warn($"пакет сцен {name}: неверный ID у {type.FullName}");
                    continue;
                }
                if (registry.Has(id))
                {
                    log.Warn($"пакет сцен {name}: ID '{id}' уже зарегистрирован");
                    continue;
                }
                registry.Register(id, () => (IScene)Activator.CreateInstance(type)!);
                log.Info($"внешняя сцена {id} из {name}");
            }
            catch (Exception e)
            {
                log.Warn($"сцена {type.FullName} из {name}: {e.GetBaseException().Message}");
            }
        }
    }

    private static string GetId(Type type)
    {
        var scene = (IScene)Activator.CreateInstance(type)!;
        try { return scene.Id; }
        finally { (scene as IDisposable)?.Dispose(); }
    }
}
