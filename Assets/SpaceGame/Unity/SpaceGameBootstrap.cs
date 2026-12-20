using System;
using PaperToWorld.Core;
using PaperToWorld.Unity;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>
    /// The one component in Game.unity. It sets up the white 2D camera and switches between the photo wizard (take
    /// photos until a spaceship, a bullet and an enemy are found) and the game itself. Everything else is created
    /// from code.
    /// </summary>
    public sealed class SpaceGameBootstrap : MonoBehaviour
    {
        private const float WorldHeight = 16f;
        private const float ShipHeight = 1.6f, BulletHeight = 0.6f, EnemyHeight = 1.2f;

        private readonly PlayerInput input = new PlayerInput();
        private PhotoWizard wizard;
        private GameSettings settings;
        private GameWorld world;
        private GameView view;
        private GameSounds sounds;

        private void Start()
        {
            var camera = Camera.main;
            camera.orthographic = true;
            camera.orthographicSize = WorldHeight / 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.white;
            sounds = gameObject.AddComponent<GameSounds>();
            // The native photo pickers reply to this object by name, so the picker lives on it.
            wizard = new PhotoWizard(gameObject.AddComponent<PaperScanSession>(), gameObject.AddComponent<PhotoPicker>(), BeginGame);
        }

        private void BeginGame(GameItems items)
        {
            view?.Dispose();
            settings = new GameSettings
            {
                FireInterval = .16f,
                BulletSpeed = 18f,
                AreaHeight = WorldHeight,
                AreaWidth = WorldHeight * Screen.width / Screen.height,
                ShipRadius = Radius(items.Ship, ShipHeight),
                BulletRadius = Radius(items.Bullet, BulletHeight),
                EnemyRadii = new float[items.Enemies.Count]
            };
            for (int i = 0; i < settings.EnemyRadii.Length; i++) settings.EnemyRadii[i] = Radius(items.Enemies[i], EnemyHeight);
            view = new GameView(items, ShipHeight, BulletHeight, EnemyHeight);
            StartGame();
        }

        private static float Radius(ImageFrame image, float height) => Mathf.Max(0.05f, HitShape.Radius(image, height));

        private void StartGame()
        {
            input.Reset();
            world = new GameWorld(settings, Environment.TickCount);
            view.ResetEffects();
        }

        private void ShowWizard()
        {
            view?.Dispose();
            view = null;
            world = null;
        }

        private void Update()
        {
            if (world == null) return;
            StepResult result = default;
            if (world.State == GameState.Playing)
            {
                result = world.Step(Mathf.Min(Time.deltaTime, 0.1f), input.Read(WorldHeight, settings.ShipSpeed));
                sounds.Play(result);
            }
            else if (input.RestartPressed()) StartGame();
            view.Sync(world, result);
        }

        private void OnGUI()
        {
            if (world == null) { wizard?.Draw(); return; }
            var previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 480f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            try
            {
                float width = Screen.width / scale, height = Screen.height / scale;
                var safe = Screen.safeArea;
                float left = safe.x / scale + 16, top = (Screen.height - safe.yMax) / scale + 12;
                float safeWidth = safe.width / scale - 32;
                float cardWidth = (safeWidth - 12) / 2;
                PaperUI.Fill(new Rect(left, top, cardWidth, 72), PaperUI.Ink);
                PaperUI.Fill(new Rect(left, top, 4, 72), PaperUI.Blue);
                var scoreLabel = PaperUI.Text(11, true);
                scoreLabel.normal.textColor = new Color(.65f, .76f, .92f);
                var scoreValue = PaperUI.Text(30, true);
                scoreValue.normal.textColor = Color.white;
                GUI.Label(new Rect(left + 16, top + 6, cardWidth - 24, 20), "FLIGHT SCORE", scoreLabel);
                GUI.Label(new Rect(left + 16, top + 25, cardWidth - 24, 40), world.Score.ToString("D4"), scoreValue);
                float hullX = left + cardWidth + 12;
                PaperUI.Fill(new Rect(hullX, top, cardWidth, 72), PaperUI.Paper);
                GUI.Label(new Rect(hullX + 14, top + 6, cardWidth - 28, 22),
                    world.Lives == 1 ? "HULL / CRITICAL" : "HULL / " + world.Lives + " LEFT", PaperUI.Text(11, true));
                float segment = (cardWidth - 28 - (settings.Lives - 1) * 5) / settings.Lives;
                for (int i = 0; i < settings.Lives; i++)
                    PaperUI.Fill(new Rect(hullX + 14 + i * (segment + 5), top + 37, segment, 18),
                        i < world.Lives ? (world.Lives == 1 ? new Color(.85f, .24f, .18f) : PaperUI.Blue)
                            : new Color(.83f, .86f, .91f));
                if (world.State == GameState.Playing)
                {
                    if (input.HasTouchScreen) DrawTouchControls(scale, height);
                    else if (world.ElapsedSeconds < 7)
                        GUI.Label(new Rect(left, height - 52, safeWidth, 32), "WASD / arrows to fly   /   Space or click to fire",
                            PaperUI.Text(17, false, TextAnchor.MiddleCenter));
                    return;
                }
                PaperUI.Fill(new Rect(0, 0, width, height), new Color(1, 1, 1, .78f));
                float panelWidth = Mathf.Min(400, safeWidth), panelX = left + (safeWidth - panelWidth) / 2;
                float panelY = Mathf.Max(top + 72, height / 2 - 170);
                PaperUI.Fill(new Rect(panelX, panelY, panelWidth, 340), PaperUI.Paper);
                GUI.Label(new Rect(panelX + 16, panelY + 20, panelWidth - 32, 54), "Nice flight!", PaperUI.Text(36, true, TextAnchor.MiddleCenter));
                GUI.Label(new Rect(panelX + 16, panelY + 78, panelWidth - 32, 50), "Final score  /  " + world.Score, PaperUI.Text(24, true, TextAnchor.MiddleCenter));
                var button = PaperUI.Button(22);
                if (PaperUI.Action(new Rect(panelX + 24, panelY + 148, panelWidth - 48, 56), "Fly again", button, true)) StartGame();
                if (PaperUI.Action(new Rect(panelX + 24, panelY + 216, panelWidth - 48, 50), "Back to drawings", button)) ShowWizard();
                GUI.Label(new Rect(panelX + 16, panelY + 282, panelWidth - 32, 32), "R or Enter to fly again", PaperUI.Text(16, false, TextAnchor.MiddleCenter));
            }
            finally { GUI.matrix = previous; }
        }

        private void DrawTouchControls(float scale, float guiHeight)
        {
            if (world.ElapsedSeconds > 7) return;
            var safe = Screen.safeArea;
            float y = guiHeight - safe.y / scale - 66;
            float width = safe.width / scale - 32;
            PaperUI.Fill(new Rect(safe.x / scale + 16, y, width, 48), PaperUI.Paper);
            GUI.Label(new Rect(safe.x / scale + 20, y, width - 8, 48),
                "DRAG TO FLY  /  HOLD TO AUTO-FIRE", PaperUI.Text(14, true, TextAnchor.MiddleCenter));
        }

        private void OnDestroy()
        {
            view?.Dispose();
            wizard?.Dispose();
        }
    }
}
