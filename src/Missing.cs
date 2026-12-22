// When the mod can't work, the player is told on the main menu, in the game's own message box, instead of finding nothing in
// the loadout screen and having to read a log.
using System.Collections;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal static class Missing
    {
        private static bool _said;
        /// <summary>What was shown.</summary>
        internal static GameObject? Shown { get; private set; }

        internal static void Say(string text)
        {
            Plugin.Log.LogError(text.Replace('\n', ' '));
            if (_said || GameManager.IsHeadless) return;
            _said = true;
            var go = new GameObject("C-75 Mothership message") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Messenger>().Text = text;
        }

        private sealed class Messenger : MonoBehaviour
        {
            internal string Text = "";

            private IEnumerator Start()
            {
                MainMenu? menu = null;
                while (menu == null || MainMenu.State != MainMenu.LoadingState.Loaded)
                {
                    yield return new WaitForSecondsRealtime(0.5f);
                    menu = FindFirstObjectByType<MainMenu>();
                }
                yield return new WaitForSecondsRealtime(0.5f);
                Show(menu);
                if (Plugin.SelfTestRun.Value) yield return SelfTest.Look(Shown != null ? "missing: shown" : "missing: NOT shown");
                Destroy(gameObject);
            }

            private void Show(MainMenu menu)
            {
                // a copy of the box that tells why one was disconnected: a dark panel, a line of text, a button that closes it
                if (!(AccessTools.Field(typeof(MainMenu), "disconnectNotification")?.GetValue(menu) is GameObject box) || box == null) return;
                var copy = Instantiate(box, box.transform.parent);
                copy.name = "C-75 Mothership message";
                Text? words = null;
                foreach (var t in copy.GetComponentsInChildren<Text>(true)) if (words == null && t.GetComponentInParent<Button>(true) == null) words = t;
                if (words == null) { Destroy(copy); return; }
                words.text = Text;
                words.fontSize = 34;
                words.alignment = TextAnchor.MiddleCenter;
                (words.horizontalOverflow, words.verticalOverflow) = (HorizontalWrapMode.Overflow, VerticalWrapMode.Overflow);
                words.rectTransform.anchoredPosition = new Vector2(0f, 34f);
                if (copy.transform.Find("Panel") is RectTransform panel) panel.sizeDelta = new Vector2(1080f, 260f);
                if (copy.GetComponentInChildren<Button>(true) is Button ok && ok.transform is RectTransform place) place.anchoredPosition = new Vector2(0f, -76f);
                copy.transform.SetAsLastSibling();
                copy.SetActive(true);
                Shown = copy;
            }
        }
    }
}
