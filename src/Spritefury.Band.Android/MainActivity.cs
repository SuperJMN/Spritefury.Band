using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;

namespace Spritefury.Band.Android;

/// <summary>Chooses the pack. Playing happens on the band.</summary>
[Activity(Name = "com.superjmn.band.spritefury.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    private const int PickPack = 1;
    private TextView status = null!;
    private Button pick = null!;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var density = Resources!.DisplayMetrics!.Density;
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.SetGravity(GravityFlags.Center);
        page.SetPadding((int)(28 * density), 0, (int)(28 * density), 0);
        page.SetBackgroundColor(Color.ParseColor("#10141F"));
        var title = new TextView(this) { Text = "Spritefury Band", TextSize = 28, Gravity = GravityFlags.Center };
        title.SetTextColor(Color.White);
        status = new TextView(this) { TextSize = 17, Gravity = GravityFlags.Center };
        status.SetTextColor(Color.ParseColor("#B9C4DA"));
        status.SetPadding(0, (int)(16 * density), 0, (int)(24 * density));
        pick = new Button(this) { Text = "Elegir pack" };
        pick.Click += (_, _) => StartActivityForResult(
            new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable)!.SetType("*/*"), PickPack);
        page.AddView(title);
        page.AddView(status);
        page.AddView(pick);
        SetContentView(page);
        ShowPack();
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickPack || resultCode != Result.Ok || data?.Data is not { } uri)
        {
            return;
        }

        pick.Enabled = false;
        status.Text = "Instalando el pack…";
        try
        {
            var name = NameOf(uri);
            await Task.Run(() =>
            {
                using var archive = ContentResolver!.OpenInputStream(uri)!;
                PhoneGame.Install(archive, name);
            });
            ShowPack();
        }
        catch (Exception e)
        {
            global::Android.Util.Log.Error("SpritefuryBand", e.ToString());
            status.Text = $"No se ha podido instalar: {e.Message}";
        }
        finally
        {
            pick.Enabled = true;
        }
    }

    private void ShowPack() => status.Text = PhoneGame.InstalledPack() is { } pack
        ? $"Pack: {pack}\n\nAbre Spritefury en la pulsera para jugar. SuppaBand debe estar conectada."
        : "Elige un pack de Spritefury (.fury) para jugar con él en la pulsera.";

    private string NameOf(global::Android.Net.Uri uri)
    {
        using var cursor = ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
        return cursor is not null && cursor.MoveToFirst() && cursor.GetString(0) is { Length: > 0 } name ? name : "pack.fury";
    }
}
