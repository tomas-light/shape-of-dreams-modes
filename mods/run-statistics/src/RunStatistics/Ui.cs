using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RunStatistics
{
    internal static class Ui
    {
        internal static readonly Color Snow = Rgb(0xf5f2ed);
        internal static readonly Color Ice = Rgb(0xc2d6e7);
        internal static readonly Color Muted = Rgb(0xa8c2d9);
        internal static readonly Color Gold = Rgb(0xffdf94);
        internal static readonly Color Cyan = Rgb(0x8adcf5);

        internal static string Language => DewSave.profileMain?.language;
        internal static string T(string key) => StatsText.Get(Language, key);

        internal static Color Rgb(int hex, byte alpha = 255) =>
            new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, alpha);

        internal static RectTransform Create(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Remove(RectTransform rect)
        {
            if (rect == null)
                return;
            rect.gameObject.SetActive(false);
            Object.Destroy(rect.gameObject);
        }

        internal static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        internal static void Fill(RectTransform rect, float x = 0, float y = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(x, y);
            rect.offsetMax = new Vector2(-x, -y);
        }

        internal static Image Paint(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        internal static RectTransform Box(Transform parent, float x, float y, float w, float h, Color color,
            string name = "Line")
        {
            var rect = Create(name, parent);
            Place(rect, x, y, w, h);
            Paint(rect, color);
            return rect;
        }

        internal static TextMeshProUGUI Label(Transform parent, float x, float y, float w, float h,
            string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left,
            bool heading = false, bool wrap = false)
        {
            var rect = Create("Text", parent);
            Place(rect, x, y, w, h);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            var global = GlobalUIManager.instance;
            label.font = heading && global.fontHeading != null ? global.fontHeading : global.fontBody;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = Mathf.Min(size, 13);
            label.enableAutoSizing = true;
            label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            label.parseCtrlCharacters = false;
            label.raycastTarget = false;
            label.alignment = align;
            label.color = color;
            label.text = text;
            return label;
        }

        // UiSymbols.png is a 5 x 4 atlas of the window artwork. Inset UVs by half a
        // texel so filtering at fractional canvas scales never samples a neighbouring tile.
        internal enum Symbol
        {
            Title, Star, Damage, Aid, Shield,
            My, Allies, Summons, Time, Info,
            Coin, Cross, Chevron, Kills, Ring,
            Corner, Glow, Stripe, Panel, Shadow
        }

        private static Texture2D _atlas;

        internal static void ReleaseAtlas()
        {
            if (_atlas != null)
                Object.Destroy(_atlas);
            _atlas = null;
        }

        internal static RawImage Icon(Transform parent, Symbol symbol, float x, float y, float w, float h,
            Color color, bool flipX = false, bool flipY = false)
        {
            if (_atlas == null)
            {
                using var input = typeof(Ui).Assembly.GetManifestResourceStream("RunStatistics.UiSymbols.png");
                using var buffer = new MemoryStream();
                input.CopyTo(buffer);
                _atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Run Statistics" };
                _atlas.LoadImage(buffer.ToArray(), true);
            }

            var rect = Create(symbol.ToString(), parent);
            Place(rect, x, y, w, h);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = _atlas;
            image.raycastTarget = false;
            image.color = color;
            float u = (int)symbol % 5 * 128 + (flipX ? 127.5f : 0.5f);
            float v = (3 - (int)symbol / 5) * 128 + (flipY ? 127.5f : 0.5f);
            image.uvRect = new Rect(u / 640, v / 512, (flipX ? -127f : 127f) / 640, (flipY ? -127f : 127f) / 512);
            return image;
        }

        internal static Button AddButton(RectTransform rect, Action action)
        {
            var target = rect.GetComponent<Graphic>();
            target.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => action());
            return button;
        }

        internal static void Click(RectTransform rect, Action action)
        {
            var button = AddButton(rect, action);
            var colors = button.colors;
            colors.highlightedColor = new Color(1.5f, 1.45f, 1.3f);
            colors.pressedColor = new Color(.75f, .8f, .9f);
            colors.fadeDuration = .08f;
            button.colors = colors;
        }

        // Match Constellation Viewer's HUD button even when it isn't installed.
        internal static RectTransform Launcher(Transform parent, Action open)
        {
            var root = Box(parent, 0, 0, 154, 36, Color.white, "RunStatisticsLauncher");
            root.anchorMin = root.anchorMax = Vector2.one;
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            root.gameObject.AddComponent<UI_GameInputPassThrough>().exceptLeftClick = true;
            var button = AddButton(root, open);
            var colors = button.colors;
            colors.normalColor = Rgb(0x292c42);
            colors.highlightedColor = Rgb(0x3e4064);
            colors.pressedColor = Rgb(0x181a2a);
            button.colors = colors;
            var label = Label(root, 0, 0, 154, 36, T("Launcher"), 18, Color.white, TextAlignmentOptions.Center);
            label.fontSizeMin = 14;
            Fill(label.rectTransform, 6, 2);
            root.gameObject.AddComponent<UiEntryFocus>();
            return root;
        }
    }
}
