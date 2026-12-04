using Phosphor.Core;
using Phosphor.Gfx;

namespace Phosphor.App.Settings;

/// <summary>
/// Источники описаний параметров для окна настроек: фильтры (IFilter.Params) и сцены (ISceneParams.Params).
/// В приложении — из каталога (рефлексия, без GL); в тестах подменяются фейками.
/// </summary>
public sealed class SettingsSpecs
{
    private static readonly SceneParamSpec SpherefieldAudioSpec = new("audio", SceneParamKind.Bool, 0f, 0f, 1f,
        "реакция освещения на музыку");

    /// <summary>Параметры фильтра по id; null — у стадии нет настроек (например сеточный шаг mono).</summary>
    public Func<string, IReadOnlyList<ParamSpec>?> Filter { get; }

    /// <summary>Параметры сцены по id; null — сцена не реализует ISceneParams.</summary>
    public Func<string, IReadOnlyList<SceneParamSpec>?> Scene { get; }

    /// <summary>Параметры оверлея или бирки по id (IOverlayParams.Params); null — не реализует IOverlayParams.</summary>
    public Func<string, IReadOnlyList<SceneParamSpec>?> Overlay { get; }

    /// <summary>Шрифт по умолчанию сцены (IPreferredFont) по id; null — не реализует, берётся общий text.font.</summary>
    public Func<string, string?> PreferredFont { get; }

    public SettingsSpecs(
        Func<string, IReadOnlyList<ParamSpec>?> filter,
        Func<string, IReadOnlyList<SceneParamSpec>?> scene,
        Func<string, IReadOnlyList<SceneParamSpec>?>? overlay = null,
        Func<string, string?>? preferredFont = null)
    {
        Filter = filter;
        Scene = scene;
        Overlay = overlay ?? (_ => null);
        PreferredFont = preferredFont ?? (_ => null);
    }

    /// <summary>Из каталога приложения. Реестры создаются при первом обращении; фильтры, сцены и оверлеи создаются без Init (GL не нужен).</summary>
    public static SettingsSpecs FromCatalog(SceneRegistry? sceneRegistry = null)
    {
        var filters = new Lazy<FilterRegistry>(() => Catalog.Filters());
        var scenes = new Lazy<SceneRegistry>(() => sceneRegistry ?? Catalog.Scenes());
        var overlays = new Lazy<IReadOnlyDictionary<string, Func<IOverlay>>>(() => Catalog.Overlays());
        var badges = new Lazy<IReadOnlyDictionary<string, Func<IBadge>>>(() => Catalog.Badges());
        return new SettingsSpecs(
            id =>
            {
                if (!filters.Value.Has(id)) return null;
                using var f = filters.Value.Create(id);
                return f.Params;
            },
            id =>
            {
                if (!scenes.Value.Has(id)) return null;
                var scene = scenes.Value.Create(id);
                try
                {
                    var specs = (scene as ISceneParams)?.Params;
                    // В тишине этот переключатель не меняет кадр. Реакция проверяется аудиотестом сцены.
                    return scene.Id == "spherefield" && specs is not null ? [.. specs, SpherefieldAudioSpec] : specs;
                }
                finally { (scene as IDisposable)?.Dispose(); }
            },
            id =>
            {
                // Оверлеи и бирки (часы, логотип) ищутся в одном месте: оба реализуют IOverlayParams
                if (overlays.Value.TryGetValue(id, out var make))
                {
                    var overlay = make();
                    try { return (overlay as IOverlayParams)?.Params; }
                    finally { (overlay as IDisposable)?.Dispose(); }
                }
                if (badges.Value.TryGetValue(id, out var makeBadge))
                {
                    var badge = makeBadge();
                    try { return (badge as IOverlayParams)?.Params; }
                    finally { (badge as IDisposable)?.Dispose(); }
                }
                return null;
            },
            id =>
            {
                if (!scenes.Value.Has(id)) return null;
                var scene = scenes.Value.Create(id);
                try { return (scene as IPreferredFont)?.PreferredFont; }
                finally { (scene as IDisposable)?.Dispose(); }
            });
    }
}
