using System.Text.Json;
using System.Text.Json.Nodes;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Util;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Spritefury.Band.Android;

/// <summary>
/// Answers the band through SuppaBand, which owns the Bluetooth link and binds this service. A request arrives as message 1 and
/// its reply leaves as message 2, both with the text in "json". Only an app signed with the same certificate gets a reply.
/// </summary>
[Service(Name = "com.superjmn.band.spritefury.GameService", Exported = true)]
public sealed class GameService : Service
{
    private const string Tag = "SpritefuryBand";
    private const int LoadingAfterMilliseconds = 1500;
    private readonly HandlerThread thread = new("juego");
    // Aparte, para que preparar un dibujo nunca retrase la respuesta a un toque.
    private readonly HandlerThread drawingThread = new("dibujos");
    private Messenger? inbox;

    public override IBinder? OnBind(Intent? intent)
    {
        if (inbox is null)
        {
            thread.Start();
            drawingThread.Start();
            inbox = new Messenger(new Inbox(this, thread.Looper!, new Handler(drawingThread.Looper!)));
        }

        return inbox.Binder;
    }

    public override void OnDestroy()
    {
        thread.QuitSafely();
        drawingThread.QuitSafely();
        base.OnDestroy();
    }

    private sealed class Inbox(GameService service, Looper looper, Handler drawings) : Handler(looper)
    {
        public override void HandleMessage(Message message)
        {
            if (message.What != 1
                || message.ReplyTo is not { } sender
                || message.Data?.GetString("json") is not { } request
                || service.PackageManager!.CheckSignatures(message.SendingUid, Process.MyUid()) != SignatureResult.Match)
            {
                return;
            }

            if (IsForDrawings(request))
            {
                drawings.Post(() => SendDrawing(sender, request));
            }
            else if (Answer(request) is { } answer)
            {
                Reply(sender, answer);
            }
        }

        private static bool IsForDrawings(string request)
        {
            try
            {
                return BandDrawings.IsFor(request);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>Without a reply the band asks again, so nothing is said while the game loads.</summary>
        private static void SendDrawing(Messenger sender, string request)
        {
            try
            {
                if (PhoneGame.Open() is not { IsCompletedSuccessfully: true, Result: { } opened })
                {
                    return;
                }

                var clock = Stopwatch.StartNew();
                var replies = opened.Drawings.Handle(request);
                foreach (var reply in replies)
                {
                    Reply(sender, reply);
                }

                Log.Info(Tag, $"Dibujo {request}: {replies.Count} mensajes en {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception e)
            {
                Log.Error(Tag, e.ToString());
            }
        }

        private static void Reply(Messenger sender, string answer)
        {
            var reply = Message.Obtain(null, 2)!;
            var data = new Bundle();
            data.PutString("json", answer);
            reply.Data = data;
            try
            {
                sender.Send(reply);
            }
            catch (RemoteException)
            {
                Log.Warn(Tag, "SuppaBand se ha ido antes de recibir la respuesta");
            }
        }

        private static string? Answer(string request)
        {
            string? id = null;
            try
            {
                id = (string?)JsonNode.Parse(request)?["id"];
                var opening = PhoneGame.Open();
                if (!opening.Wait(LoadingAfterMilliseconds))
                {
                    return Notice(id, "espera", "Cargando el juego…");
                }

                if (opening.Result is not { } opened)
                {
                    return Notice(id, "error", "Abre Spritefury Band en el móvil y elige un pack");
                }

                var clock = Stopwatch.StartNew();
                var answer = opened.Channel.Handle(request);
                Log.Info(Tag, $"Respuesta en {clock.ElapsedMilliseconds} ms");
                return answer;
            }
            catch (Exception e)
            {
                Log.Error(Tag, e.ToString());
                return Notice(id, "error", "El juego ha fallado en el móvil");
            }
        }

        private static string? Notice(string? id, string kind, string text) =>
            id is null ? null : JsonSerializer.Serialize(new Dictionary<string, string> { ["id"] = id, [kind] = text });
    }
}
