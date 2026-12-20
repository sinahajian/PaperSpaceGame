using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PaperToWorld.Application;
using PaperToWorld.Core;
using PaperToWorld.Processing;
using PaperToWorld.Unity;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>
    /// The start screen. Home shows three picture cards (spaceship, bullet, enemy), one photo row, and one big
    /// button that starts the game. The player takes photos until all three cards are ready. A second screen
    /// ("Edit my drawings") shows every found drawing, where its role can be changed, it can be turned (fronts must
    /// point up) or removed. Drawn with IMGUI in one centered column with rounded shapes made from code.
    /// </summary>
    public sealed class PhotoWizard : IDisposable
    {
        private static readonly Color InkColor = new Color(0.10f, 0.16f, 0.24f);       // same ink and blue as the game HUD (PaperUI)
        private static readonly Color MutedColor = new Color(0.45f, 0.48f, 0.54f);
        private static readonly Color BlueColor = new Color(0.12f, 0.34f, 0.75f);
        private static readonly Color GreenColor = new Color(0.16f, 0.6f, 0.28f);
        private static readonly Color LightColor = new Color(0.88f, 0.92f, 0.98f);
        private const float CardHeight = 150f, Gap = 10f;
        private const int Radius = 14;

        private readonly PaperScanSession session;
        private readonly PhotoPicker picker;
        private readonly Action<GameItems> onStart;
        private readonly ItemCollection items = new ItemCollection();
        private readonly DrawingClassifier classifier = new DrawingClassifier();
        private readonly Dictionary<ItemEntry, Texture2D> thumbnails = new Dictionary<ItemEntry, Texture2D>();
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private GameItems saved;
        private IReadOnlyList<ItemEntry> lastEntries = new ItemEntry[0];
        private PaperScan lastScan;
        private string status = "Take a photo of your drawings, or pick one from the gallery.";
        private bool busy;
        private int page;
        private readonly List<Texture2D> shapes = new List<Texture2D>();
        private GUIStyle panel, title, subtitle, slotName, slotHint, status_, pill, dark, light, darkSmall, lightSmall, small, centeredSmall;
        private bool editing;

        public PhotoWizard(PaperScanSession session, PhotoPicker picker, Action<GameItems> onStart)
        {
            this.session = session;
            this.picker = picker;
            this.onStart = onStart;
            saved = LastDrawings.Load();
        }

        // ---------------------------------------------------------------- actions

        private async void Run(Func<CancellationToken, Task> action)
        {
            if (busy) return;
            busy = true;
            try { await action(lifetime.Token); }
            catch (OperationCanceledException) { status = "Cancelled."; }
            catch (Exception exception) { status = exception.Message; Debug.LogWarning("Photo wizard: " + exception.Message); }
            finally { busy = false; }
        }

        private async Task FromPicker(bool camera, CancellationToken token)
        {
            status = camera ? "Opening the camera..." : "Choose a photo...";
            string path = camera ? await picker.CaptureAsync(token) : await picker.PickAsync(token);
            if (string.IsNullOrEmpty(path)) { status = "No photo chosen."; return; }
            await Scan(new FileImageSource(path), token);
        }

        private async Task Scan(IImageSource source, CancellationToken token)
        {
            status = "Looking for drawings...";
            await session.LoadAsync(source, token);
            lastScan = session.Result;
            if (lastScan == null) { status = "The scan was interrupted. Try again."; return; }
            var found = classifier.ClassifyAll(lastScan);
            lastEntries = items.AddPhoto(found);
            page = 0;
            status = Summarize(found);
        }

        private string Summarize(IReadOnlyList<ClassifiedDrawing> found)
        {
            if (found.Count == 0) return "No drawings found. Show the whole page from above, in even light.";
            var parts = new List<string>();
            AddCount(parts, found, ItemRole.Spaceship, "spaceship");
            AddCount(parts, found, ItemRole.Bullet, "bullet");
            AddCount(parts, found, ItemRole.Enemy, "enemy");
            int unused = found.Count(f => f.Role == ItemRole.None);
            string text = "Found " + found.Count + (found.Count == 1 ? " drawing" : " drawings") +
                (parts.Count > 0 ? ": " + string.Join(", ", parts) : "") + ".";
            if (unused > 0) text += " " + unused + " not used (no clear blue, red or green); set their role by hand if needed.";
            return text + (items.IsComplete ? " Everything is ready: press Start game." : " Still needed: " + Needed() + ".");
        }

        private static void AddCount(List<string> parts, IReadOnlyList<ClassifiedDrawing> found, ItemRole role, string name)
        {
            int n = found.Count(f => f.Role == role);
            if (n > 0) parts.Add(n + " " + name + (n > 1 && role == ItemRole.Enemy ? "s" : n > 1 ? "s" : ""));
        }

        private string Needed()
        {
            var needed = new List<string>();
            if (items.Count(ItemRole.Spaceship) == 0) needed.Add("a spaceship (blue)");
            if (items.Count(ItemRole.Bullet) == 0) needed.Add("a bullet (red)");
            if (items.Count(ItemRole.Enemy) == 0) needed.Add("an enemy (green)");
            return string.Join(", ", needed);
        }

        private void SetRole(ItemEntry entry, ItemRole role)
        {
            items.SetRole(entry, role);
            status = items.IsComplete ? "Everything is ready: press Start game." : "Still needed: " + Needed() + ".";
        }

        private void Rotate(ItemEntry entry) { items.Rotate(entry); DropThumbnail(entry); }

        private void Remove(ItemEntry entry)
        {
            items.Remove(entry);
            DropThumbnail(entry);
            status = items.IsComplete ? "Everything is ready: press Start game." : "Still needed: " + Needed() + ".";
        }

        private void DropThumbnail(ItemEntry entry)
        {
            if (thumbnails.TryGetValue(entry, out var texture)) { UnityEngine.Object.Destroy(texture); thumbnails.Remove(entry); }
        }

        // ---------------------------------------------------------------- drawing

        private Texture2D Shape(Color color)
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var corner = new Vector2(Mathf.Clamp(x + 0.5f, Radius, size - Radius), Mathf.Clamp(y + 0.5f, Radius, size - Radius));
                float alpha = Mathf.Clamp01(Radius - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), corner) + 0.5f);
                pixels[y * size + x] = new Color(color.r, color.g, color.b, color.a * alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            shapes.Add(texture);
            return texture;
        }

        private void MakeStyles()
        {
            if (panel != null) return;
            var white = Shape(Color.white);
            var pressed = Shape(new Color(0.8f, 0.8f, 0.8f, 1f));
            GUIStyle Text(int size, FontStyle fontStyle, TextAnchor anchor, Color color, bool wrap = false)
            {
                var style = new GUIStyle { fontSize = size, fontStyle = fontStyle, alignment = anchor, wordWrap = wrap, clipping = TextClipping.Clip };
                style.normal.textColor = color;
                return style;
            }
            GUIStyle Button(int size, Color text)
            {
                var style = Text(size, FontStyle.Bold, TextAnchor.MiddleCenter, text);
                style.border = new RectOffset(Radius, Radius, Radius, Radius);
                style.normal.background = white;
                style.hover.background = white;
                style.active.background = pressed;
                style.focused.background = white;
                foreach (var state in new[] { style.hover, style.active, style.focused }) state.textColor = text;
                return style;
            }
            panel = new GUIStyle { border = new RectOffset(Radius, Radius, Radius, Radius) };
            panel.normal.background = white;
            title = Text(36, FontStyle.Bold, TextAnchor.MiddleCenter, InkColor);
            subtitle = Text(17, FontStyle.Normal, TextAnchor.MiddleCenter, MutedColor);
            slotName = Text(21, FontStyle.Bold, TextAnchor.MiddleLeft, InkColor);
            slotHint = Text(15, FontStyle.Normal, TextAnchor.MiddleLeft, MutedColor);
            status_ = Text(16, FontStyle.Normal, TextAnchor.MiddleCenter, InkColor, true);
            pill = Text(14, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            small = Text(15, FontStyle.Normal, TextAnchor.UpperLeft, InkColor, true);
            centeredSmall = Text(14, FontStyle.Normal, TextAnchor.MiddleCenter, MutedColor, true);
            dark = Button(22, Color.white);
            light = Button(20, InkColor);
            darkSmall = Button(14, Color.white);
            lightSmall = Button(14, InkColor);
        }

        private static Color Tint(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private bool Press(Rect rect, string text, Color tint, GUIStyle style)
        {
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = tint;
            bool clicked = GUI.Button(rect, text, style);
            GUI.backgroundColor = previous;
            return clicked;
        }

        private void Fill(Rect rect, Color tint)
        {
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = tint;
            GUI.Box(rect, GUIContent.none, panel);
            GUI.backgroundColor = previous;
        }

        public void Draw()
        {
            MakeStyles();
            float scale = Mathf.Min(Screen.width / 480f, Screen.height / 780f);
            float width = Screen.width / scale, height = Screen.height / scale;
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (items.Entries.Count == 0) editing = false;
            float columnWidth = Mathf.Min(width - 32f, editing ? 640f : 440f);
            float top = editing ? 16f : 16f + Mathf.Max(0f, (height - 650f) * 0.3f);
            var column = new Rect((width - columnWidth) / 2f, top, columnWidth, height - top - 16f);
            if (editing) DrawEditor(column); else DrawHome(column);
            GUI.matrix = previous;
        }

        // ---------------------------------------------------------------- home

        private void DrawHome(Rect column)
        {
            float y = column.y;
            GUI.Label(new Rect(column.x, y, column.width, 46), "Paper Space Game", title);
            y += 48;
            GUI.Label(new Rect(column.x, y, column.width, 24), "Draw it. Photograph it. Play it.", subtitle);
            y += 40;
            DrawSlot(new Rect(column.x, y, column.width, 76), ItemRole.Spaceship, "Spaceship", "Draw it in blue", new Color(0.16f, 0.4f, 0.85f)); y += 84;
            DrawSlot(new Rect(column.x, y, column.width, 76), ItemRole.Bullet, "Bullet", "Draw it in red", new Color(0.82f, 0.18f, 0.2f)); y += 84;
            DrawSlot(new Rect(column.x, y, column.width, 76), ItemRole.Enemy, "Enemy", "Draw one or more in green", new Color(0.16f, 0.6f, 0.28f)); y += 90;

            GUI.Label(new Rect(column.x, y, column.width, 52), busy ? status + " ..." : status, status_);
            y += 58;

            GUI.enabled = !busy;
            float half = (column.width - Gap) / 2f;
            if (Press(new Rect(column.x, y, half, 56), "Take photo", BlueColor, dark)) Run(t => FromPicker(true, t));
            if (Press(new Rect(column.x + half + Gap, y, half, 56), "Gallery", LightColor, light)) Run(t => FromPicker(false, t));
            y += 70;

            var startRect = new Rect(column.x, y, column.width, 64);
            if (items.IsComplete) { if (Press(startRect, "Launch game", GreenColor, dark)) StartGame(); }
            else if (saved != null) { if (Press(startRect, "Play with my last drawings", GreenColor, dark)) onStart(saved); }
            else { GUI.enabled = false; Press(startRect, "Launch game", LightColor, light); }
            GUI.enabled = !busy;
            y += 76;

            if (items.Entries.Count > 0)
            {
                if (Press(new Rect(column.x + column.width * 0.2f, y, column.width * 0.6f, 40), "Edit my drawings (" + items.Entries.Count + ")", LightColor, lightSmall)) editing = true;
                y += 48;
            }
            if (Application.isEditor || Debug.isDebugBuild)
                if (Press(new Rect(column.x + column.width * 0.2f, y, column.width * 0.6f, 30), "Test sheet (development)", Color.clear, lightSmall))
                    Run(t => Scan(new InMemorySource(TestSheet.Create()), t));
            GUI.enabled = true;
        }

        private void StartGame()
        {
            saved = items.Build();
            LastDrawings.Save(saved);
            onStart(saved);
        }

        private void DrawSlot(Rect rect, ItemRole role, string name, string hint, Color tint)
        {
            int count = items.Count(role);
            Fill(rect, Tint(tint, count > 0 ? 0.16f : 0.07f));
            var box = new Rect(rect.x + 10, rect.y + 10, 56, 56);
            Fill(box, Color.white);
            var entry = items.Entries.Where(e => e.Role == role).OrderByDescending(e => (long)e.Image.Width * e.Image.Height).FirstOrDefault();
            if (entry != null) GUI.DrawTexture(new Rect(box.x + 4, box.y + 4, 48, 48), Thumbnail(entry), ScaleMode.ScaleToFit);
            else GUI.Label(box, "?", new GUIStyle(title) { fontSize = 30, normal = { textColor = Tint(tint, 0.7f) } });
            GUI.Label(new Rect(rect.x + 78, rect.y + 10, rect.width - 78 - 92, 28), name, slotName);
            GUI.Label(new Rect(rect.x + 78, rect.y + 38, rect.width - 78 - 92, 26), count > 1 ? count + " found" : count == 1 ? "Found" : hint, slotHint);
            var pillRect = new Rect(rect.xMax - 90, rect.y + 24, 80, 28);
            Fill(pillRect, count > 0 ? GreenColor : LightColor);
            var pillStyle = count > 0 ? pill : new GUIStyle(pill) { normal = { textColor = MutedColor } };
            GUI.Label(pillRect, count > 0 ? "Ready" : "Needed", pillStyle);
        }

        // ---------------------------------------------------------------- editor

        private void DrawEditor(Rect column)
        {
            if (Press(new Rect(column.x, column.y, 110, 44), "< Back", LightColor, light)) editing = false;
            GUI.Label(new Rect(column.x + 122, column.y, column.width - 122, 44), "Your drawings", new GUIStyle(title) { fontSize = 26, alignment = TextAnchor.MiddleLeft });
            float y = column.y + 50;
            GUI.Label(new Rect(column.x, y, column.width, 40), "Choose what each drawing is. Skip means it is not used. Turn it until its front points up.", centeredSmall);
            y += 44;
            DrawPhotoAndCards(new Rect(column.x, y, column.width, column.yMax - y));
        }

        private Texture2D Thumbnail(ItemEntry entry)
        {
            if (!thumbnails.TryGetValue(entry, out var texture))
                thumbnails[entry] = texture = TextureFrameConverter.Write(FrameResizer.Fit(entry.Image, 128));
            return texture;
        }

        private void DrawPhotoAndCards(Rect area)
        {
            float y = area.y;
            if (session.Snapshot != null && lastScan != null)
            {
                float previewHeight = Mathf.Min(area.height * 0.4f, area.width * 0.75f);
                DrawPreview(new Rect(area.x, y, area.width, previewHeight));
                y += previewHeight + Gap;
            }
            DrawCards(new Rect(area.x, y, area.width, area.yMax - y));
        }

        private void DrawPreview(Rect area)
        {
            var texture = session.Snapshot;
            float aspect = (float)texture.width / texture.height;
            float w = Mathf.Min(area.width, area.height * aspect), h = w / aspect;
            var rect = new Rect(area.x + (area.width - w) / 2f, area.y, w, h);
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill);
            for (int i = 0; i < lastEntries.Count && i < lastScan.Drawings.Count; i++)
            {
                var entry = lastEntries[i];
                if (!items.Entries.Contains(entry)) continue;
                var b = lastScan.Drawings[i].Bounds;
                var box = new Rect(rect.x + b.X * w / lastScan.Width, rect.y + (lastScan.Height - b.Y - b.Height) * h / lastScan.Height,
                    b.Width * w / lastScan.Width, b.Height * h / lastScan.Height);
                Border(box, RoleColor(entry.Role), 3f);
            }
        }

        private static void Border(Rect r, Color color, float t)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static Color RoleColor(ItemRole role)
        {
            switch (role)
            {
                case ItemRole.Spaceship: return new Color(0.16f, 0.4f, 0.85f);
                case ItemRole.Bullet: return new Color(0.82f, 0.18f, 0.2f);
                case ItemRole.Enemy: return new Color(0.16f, 0.6f, 0.28f);
                default: return new Color(0.55f, 0.58f, 0.62f);
            }
        }

        private static string RoleName(ItemRole role) => role == ItemRole.None ? "Not used" : role.ToString();

        private static int CardColumns(float width) => Mathf.Max(1, (int)((width + Gap) / (220 + Gap)));

        private void DrawCards(Rect area)
        {
            var all = items.Entries.Reverse().ToList();                    // newest first
            if (all.Count == 0) return;
            int columns = area.width >= 560f ? 3 : 2;
            int rows = Mathf.Max(1, (int)((area.height - 44f) / (CardHeight + Gap)));
            int perPage = rows * columns, pages = (all.Count + perPage - 1) / perPage;
            page = Mathf.Clamp(page, 0, pages - 1);
            float cardWidth = (area.width - Gap * (columns - 1)) / columns;
            var shown = all.Skip(page * perPage).Take(perPage).ToList();
            for (int i = 0; i < shown.Count; i++)
                DrawCard(new Rect(area.x + (i % columns) * (cardWidth + Gap), area.y + (i / columns) * (CardHeight + Gap), cardWidth, CardHeight), shown[i]);
            float y = area.y + rows * (CardHeight + Gap);
            GUI.Label(new Rect(area.x + 90, y, area.width - 180, 36), all.Count + (all.Count == 1 ? " drawing" : " drawings") +
                (pages > 1 ? ", page " + (page + 1) + " of " + pages : ""), centeredSmall);
            if (pages > 1)
            {
                GUI.enabled = page > 0;
                if (Press(new Rect(area.x, y, 84, 36), "< Prev", LightColor, lightSmall)) page--;
                GUI.enabled = page < pages - 1;
                if (Press(new Rect(area.xMax - 84, y, 84, 36), "Next >", LightColor, lightSmall)) page++;
                GUI.enabled = true;
            }
        }

        private void DrawCard(Rect r, ItemEntry entry)
        {
            var tint = RoleColor(entry.Role);
            Fill(r, Tint(tint, 0.14f));
            GUI.DrawTexture(new Rect(r.x + 8, r.y + 8, 64, 64), Thumbnail(entry), ScaleMode.ScaleToFit);
            GUI.Label(new Rect(r.x + 80, r.y + 8, r.width - 86, 64), "Photo " + entry.Photo + "\n" + RoleName(entry.Role), small);
            float buttonWidth = (r.width - 16 - 3 * 4) / 4f;
            var roles = new[] { ItemRole.Spaceship, ItemRole.Bullet, ItemRole.Enemy, ItemRole.None };
            var names = new[] { "Ship", "Bullet", "Enemy", "Skip" };
            for (int i = 0; i < roles.Length; i++)
            {
                bool selected = entry.Role == roles[i];
                if (Press(new Rect(r.x + 8 + i * (buttonWidth + 4), r.y + 76, buttonWidth, 32), names[i], selected ? RoleColor(roles[i]) : Color.white, selected ? darkSmall : lightSmall))
                    SetRole(entry, roles[i]);
            }
            float half = (r.width - 16 - 4) / 2f;
            if (Press(new Rect(r.x + 8, r.y + 112, half, 32), "Turn", Color.white, lightSmall)) Rotate(entry);
            if (Press(new Rect(r.x + 12 + half, r.y + 112, half, 32), "Remove", Color.white, lightSmall)) Remove(entry);
        }

        public void Dispose()
        {
            lifetime.Cancel();
            lifetime.Dispose();
            foreach (var texture in thumbnails.Values) if (texture != null) UnityEngine.Object.Destroy(texture);
            thumbnails.Clear();
            foreach (var shape in shapes) if (shape != null) UnityEngine.Object.Destroy(shape);
            shapes.Clear();
        }

        private sealed class InMemorySource : IImageSource
        {
            private readonly ImageFrame frame;
            public InMemorySource(ImageFrame frame) { this.frame = frame; }
            public Task<ImageFrame> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(frame);
        }
    }
}
