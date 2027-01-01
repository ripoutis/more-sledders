using System;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MoreSledders
{
    internal static class Counter
    {
        private const string Address = "https://more-sledders.pages.dev/here";

        private static string address;
        private static Coroutine running;

        internal static Pref<bool> Allowed { get; private set; }
        internal static bool On { get { return !string.IsNullOrEmpty(address); } }

        internal static void Init(Prefs prefs)
        {
            address = Environment.GetEnvironmentVariable("MORESLEDDERS_COUNTER");
            if (string.IsNullOrEmpty(address)) address = Address;
            Allowed = prefs.Toggle("counted", true, "Count me as a player", "Sends me your Steam ID, your mod version and when you play, so I know how many people use this. That's all I save. Turn it off if you don't want that.");
        }

        internal static void Begin()
        {
            if (On && running == null) running = Host.Instance.StartCoroutine(Report());
        }

        private static IEnumerator Report()
        {
            var first = true;
            while (true)
            {
                var id = Allowed.Value && !Offend.Stopped ? Account() : 0;
                if (id == 0)
                {
                    yield return new WaitForSecondsRealtime(5f);
                    continue;
                }
                using (var request = new UnityWebRequest(address, UnityWebRequest.kHttpVerbPOST))
                {
                    var body = "{\"id\":\"" + id + "\",\"version\":\"" + Boot.Version + "\",\"start\":" + (first ? "true" : "false") + "}";
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" };
                    request.downloadHandler = new DownloadHandlerBuffer();
                    request.timeout = 20;
                    yield return request.SendWebRequest();
                    if (request.result == UnityWebRequest.Result.Success) first = false;
                    else Log.Debug("Counter", "No answer: " + request.error);
                }
                yield return new WaitForSecondsRealtime(300f);
            }
        }

        private static ulong Account()
        {
            try
            {
                return AskSteam();
            }
            catch (Exception e)
            {
                Log.Once("Counter", "Asking Steam for the account failed", e);
                return 0;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ulong AskSteam()
        {
            return Steamworks.SteamClient.IsValid ? Steamworks.SteamClient.SteamId.Value : 0;
        }
    }
}
