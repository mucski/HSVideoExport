using System;
using System.Reflection;
using Harmony;
using HSUIKit;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace HSVideoExport.UI
{
    // Studio toolbar toggle for the settings window: clones "Button Center", places it in the
    // first free cell of the toolbar grid (the convention other HS1 mods use), silences the
    // template's own listeners and resets its tint.
    // The Harmony postfix is looked up by name ("AfterStart"), so this type must not be renamed.
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class ToolbarButton
    {
        private const int ColumnWidth = 40, FirstRowOffset = 80, RowHeight = 40, MaxCells = 32;
        private static GameObject _button;
        private static Image _image;
        private static bool _on;

        private static readonly FieldInfo ButtonUndoField =
            typeof(StudioScene).GetField("buttonUndo", BindingFlags.NonPublic | BindingFlags.Instance);

        public static void Install()
        {
            MethodInfo start = typeof(StudioScene).GetMethod("Start", BindingFlags.Public | BindingFlags.Instance);
            if (ReferenceEquals(start, null) || ReferenceEquals(ButtonUndoField, null))
            {
                Log.Info("toolbar", "ToolbarButton: StudioScene.Start or buttonUndo not found - no toolbar button.");
                return;
            }
            HarmonyInstance.Create("com.mucski.hsvideoexport.toolbar").Patch(start, null, new HarmonyMethod(typeof(ToolbarButton), "AfterStart"));
        }

        private static void AfterStart(StudioScene __instance)
        {
            try
            {
                Add(__instance);
            }
            catch (Exception e)
            {
                Log.Info("toolbar", "ToolbarButton: could not add the button: " + e);
            }
        }

        public static void SetOn(bool on)
        {
            _on = on;
            if (_image != null) _image.color = on ? Theme.Accent : new Color(0.86f, 0.86f, 0.86f, 1f);
        }

        public static void SetVisible(bool visible)
        {
            if (_button != null) _button.SetActive(visible);
        }

        private static void Add(StudioScene scene)
        {
            Button undo = ButtonUndoField.GetValue(scene) as Button;
            if (undo == null || undo.transform.parent == null) return;
            Transform row = undo.transform.parent;
            if (row.Find("Button HSVideoExport") != null) return;
            Transform template = row.Find("Button Center");
            if (template == null) return;
            RectTransform templateRect = (RectTransform)template;

            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject);
            clone.name = "Button HSVideoExport";
            clone.transform.SetParent(row, true);
            clone.transform.localScale = template.localScale;
            RectTransform rect = (RectTransform)clone.transform;
            rect.anchorMin = templateRect.anchorMin;
            rect.anchorMax = templateRect.anchorMax;
            rect.offsetMin = templateRect.offsetMin;
            rect.offsetMax = templateRect.offsetMax;
            int cell = FindFreeCell(row, rect, templateRect);
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(cell % 2 * ColumnWidth, FirstRowOffset + cell / 2 * RowHeight);

            Button button = clone.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
                button.onClick.AddListener(ExportRoot.ToggleWindow);
                ColorBlock colors = button.colors;
                colors.normalColor = colors.highlightedColor = colors.pressedColor = colors.disabledColor = Color.white;
                colors.colorMultiplier = 1f;
                button.colors = colors;
            }
            _image = ToolbarBackground.Apply(clone);
            _image.sprite = Icon();
            _image.type = Image.Type.Simple;
            _button = clone;
            SetOn(_on);
            clone.SetActive(true);
        }

        private static int FindFreeCell(Transform row, RectTransform self, RectTransform template)
        {
            bool[] occupied = new bool[MaxCells];
            for (int i = 0; i < row.childCount; i++)
            {
                Transform child = row.GetChild(i);
                if (child == self.transform) continue;
                RectTransform childRect = child as RectTransform;
                if (childRect == null) continue;
                Vector2 relative = childRect.anchoredPosition - template.anchoredPosition;
                for (int cell = 0; cell < MaxCells; cell++)
                {
                    if (Mathf.Abs(relative.x - cell % 2 * ColumnWidth) <= 2f && Mathf.Abs(relative.y - (FirstRowOffset + cell / 2 * RowHeight)) <= 2f)
                    {
                        occupied[cell] = true;
                        break;
                    }
                }
            }
            for (int cell = 0; cell < MaxCells; cell++)
                if (!occupied[cell]) return cell;
            return MaxCells;
        }

        // A film frame: rounded outline with sprocket holes top and bottom and a play triangle inside.
        internal static Sprite Icon()
        {
            return Sprites.Custom("hsvideoexport_icon", 32, delegate(float x, float y)
            {
                float ox = Mathf.Abs(x - 16f) - 12.5f, oy = Mathf.Abs(y - 16f) - 10f;
                float outside = Mathf.Sqrt(Mathf.Max(ox, 0f) * Mathf.Max(ox, 0f) + Mathf.Max(oy, 0f) * Mathf.Max(oy, 0f)) + Mathf.Min(Mathf.Max(ox, oy), 0f);
                float frame = Mathf.Clamp01(1.4f - Mathf.Abs(outside + 0.5f));
                float holes = 0f;
                if (Mathf.Abs(Mathf.Abs(y - 16f) - 7.5f) < 1.3f && Mathf.Repeat(x - 5f, 5f) < 2.2f && x > 5f && x < 28f) holes = 1f;
                float px = x - 13f, py = y - 16f;
                float tri = (px > 0f && px < 7f && Mathf.Abs(py) < (7f - px) * 0.62f) ? 1f : 0f;
                return Mathf.Max(frame, Mathf.Max(holes, tri));
            });
        }
    }
}
