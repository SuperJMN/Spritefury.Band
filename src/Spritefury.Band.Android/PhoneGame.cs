using Spritefury.Arena.Game.Packs;
using Spritefury.Arena.Game.Tower;

namespace Spritefury.Band.Android;

/// <summary>The game of this phone: its installed pack, its saves and the battle in progress. One per process.</summary>
internal static class PhoneGame
{
    private const string Locale = "es-ES";
    private static readonly Lock Gate = new();
    private static Task<Opened?>? loading;

    private static string Files => global::Android.App.Application.Context.FilesDir!.AbsolutePath;

    private static string Packs => Path.Combine(Files, "packs");

    /// <summary>Null when no pack is installed. The first call loads it, which takes a few seconds.</summary>
    public static Task<Opened?> Open()
    {
        lock (Gate)
        {
            if (loading is null or { IsFaulted: true } or { IsCompletedSuccessfully: true, Result: null })
            {
                loading = Task.Run(Load);
            }

            return loading;
        }
    }

    public static string? InstalledPack() => InstalledPackCatalog.ListBasePacks(Packs).FirstOrDefault()?.DisplayName;

    /// <summary>Installs a pack and leaves the current battle. Saves of the previous pack are kept.</summary>
    public static string Install(Stream archive, string name)
    {
        var installed = new PackArchiveInstaller().Install(archive, name, Packs, locale: Locale);
        foreach (var other in InstalledPackCatalog.ListBasePacks(Packs).Where(x => x.RootDirectory != installed.RootDirectory))
        {
            Directory.Delete(other.RootDirectory, recursive: true);
        }

        lock (Gate)
        {
            loading = null;
        }

        return installed.DisplayName;
    }

    private static Opened? Load()
    {
        if (InstalledPackCatalog.ListBasePacks(Packs).FirstOrDefault() is not { } pack)
        {
            return null;
        }

        var session = new PackLoadService().Load(pack.RootDirectory, Locale);
        if (!session.IsPlayable)
        {
            throw new InvalidDataException("El pack instalado no se puede jugar.");
        }

        var game = new BandGame(session, pack.RootDirectory, new TowerSaveStore(Path.Combine(Files, "saves"), Warn));
        return new Opened(new BandChannel(game, BandDrawings.Fingerprint(session)), new BandDrawings(session, game));
    }

    internal sealed record Opened(BandChannel Channel, BandDrawings Drawings);

    private static void Warn(string message) => global::Android.Util.Log.Warn("SpritefuryBand", message);
}
