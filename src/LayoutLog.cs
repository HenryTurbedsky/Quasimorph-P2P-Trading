using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// Development helper. Writes how the game's screens are put together to a text file
    /// next to Player.log, so we can see which parts to reuse.
    /// </summary>
    internal static class LayoutLog
    {
        private const string FileName = "QuasiTrade_layout.txt";
        private static bool _written;

        /// <summary>Does its work once per game start. Never throws.</summary>
        public static void WriteOnce(params Component[] screens)
        {
            if (_written) return;
            _written = true;
            try
            {
                var text = new StringBuilder();
                text.AppendLine("Game " + Application.version + ". Off = switched off when this was written.");
                foreach (Component screen in screens)
                {
                    if (screen == null) continue;
                    text.AppendLine().AppendLine("== " + screen.GetType().Name);
                    Describe(screen.transform, 0, text);
                }
                string path = Path.Combine(Application.persistentDataPath, FileName);
                File.WriteAllText(path, text.ToString());
                Debug.Log("[QuasiTrade] Screen layout written to " + path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't write the screen layout: " + e.Message);
            }
        }

        private static void Describe(Transform item, int depth, StringBuilder text)
        {
            text.Append(' ', depth * 2).Append(item.name);
            if (!item.gameObject.activeSelf) text.Append(" (off)");

            var rect = item as RectTransform;
            if (rect != null)
                text.Append(" pos").Append(rect.anchoredPosition).Append(" size").Append(rect.sizeDelta)
                    .Append(" anchors").Append(rect.anchorMin).Append(rect.anchorMax);

            foreach (Component component in item.GetComponents<Component>())
            {
                if (component == null || component is Transform || component is CanvasRenderer) continue;
                text.Append(" [").Append(component.GetType().Name);
                var image = component as Image;
                if (image != null && image.sprite != null) text.Append(' ').Append(image.sprite.name);
                var label = component as TMP_Text;
                if (label != null) text.Append(" \"").Append((label.text ?? "").Replace('\n', ' ')).Append('"');
                text.Append(']');
            }
            text.AppendLine();

            foreach (Transform child in item) Describe(child, depth + 1, text);
        }
    }
}
