using System;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Eternal_Damnation_Final
{
    /// <summary>
    /// ETERNAL DAMNATION prototype.
    /// Step 1: soldier, chase camera, rifle, Swarm Drones, kill feel, HUD.
    /// Step 2: endless streamed AI Wasteland with full verticality, hazards, camera collision, flow-field pathing.
    /// Step 3: Hunter-Killers, Logic Glitchers, 9-slot arsenal (rifle, 4 melee, 4 spells) with soft auto-aim.
    /// Cross-platform (DesktopGL): no Windows-only APIs, no custom shaders, no content files.
    /// </summary>
    public class Game1 : Game
    {
        readonly GraphicsDeviceManager _graphics;
        SpriteBatch _sb;
        Texture2D _px;

        Renderer3D _r;
        World _world;
        readonly FlowField _flow = new();
        Models _models;
        readonly InputMap _in = new();
        readonly FirstPersonCamera _cam = new();
        readonly Player _player = new();
        readonly Weapon _gun = new();
        readonly Horde _horde = new();
        readonly Arsenal _arsenal = new();
        readonly Projectiles _proj = new();
        readonly FireZones _fires = new();
        float _burnSfxTimer;
        readonly Spawner _spawner = new();
        readonly Random _rng = new(12345);
        Feedback _fx;
        Sfx _sfx;
        Hud _hud;

        GameState _state;
        float _runTime, _stateTime, _slagSfxTimer, _time;
        bool _debug, _aimOnEnemy;
        int _windowedW = 1280, _windowedH = 720;

        readonly Stopwatch _sw = new();
        double _updMs, _drawMs, _fpsTimer;
        int _frames, _fps;

        // Dev harness: `dotnet run -- --bot [--shots <dir>] [--secs N]` autoplays (cycling all 9 weapons) against
        // ~300 enemies, saves screenshots, prints CPU frame timings + GC counts, then exits. Same on Windows and macOS.
        readonly bool _bot;
        readonly string _shotDir;
        readonly float _botSecs = 20f;
        float _botT, _nextShot = 0.24f;
        readonly int _botWeapon = -1;   // --weapon N (1–9): hold one weapon instead of cycling
        readonly bool _botStill;        // --still: stand still and spin (tests melee/spells vs a surrounding horde)
        readonly int _botTanks = 2;     // --tanks N: Mech Tanks kept alive around the bot
        readonly bool _botClean;        // --clean: no drones/hunters/glitchers, bot aims at the nearest tank (armour test)
        readonly bool _viewer;          // --viewer: model viewer — no enemies, close orbit camera, weapons cycle
        GameState? _botShow;            // --show title|won|dead|paused: after 2 s of bot play, switch to that screen (for screenshots)
        Vector3 _viewerHome;
        int _botTankKills, _botLastStage = -1;
        int _shotN, _botFrames, _gcStart;
        double _botCpuSum, _botCpuMax, _lastUpd;

        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = 1280,
                PreferredBackBufferHeight = 720,
                GraphicsProfile = GraphicsProfile.HiDef,
                SynchronizeWithVerticalRetrace = true,
                HardwareModeSwitch = false, // borderless fullscreen; behaves the same on Windows and macOS
                PreferMultiSampling = false,
            };
            Content.RootDirectory = "Content";
            IsFixedTimeStep = true;
            TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 60.0);
            IsMouseVisible = true;
            Window.Title = "ETERNAL DAMNATION (prototype)";
            Window.AllowUserResizing = true;
            Window.ClientSizeChanged += OnResize;

            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--bot") _bot = true;
                else if (args[i] == "--shots" && i + 1 < args.Length) _shotDir = args[++i];
                else if (args[i] == "--secs" && i + 1 < args.Length && float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) _botSecs = s;
                else if (args[i] == "--weapon" && i + 1 < args.Length && int.TryParse(args[++i], out var wpn)) _botWeapon = Math.Clamp(wpn - 1, 0, Arsenal.Count - 1);
                else if (args[i] == "--still") _botStill = true;
                else if (args[i] == "--clean") _botClean = true;
                else if (args[i] == "--viewer") { _viewer = true; _bot = true; }
                else if (args[i] == "--tanks" && i + 1 < args.Length && int.TryParse(args[++i], out var nt)) _botTanks = Math.Clamp(nt, 0, Tanks.Max);
                else if (args[i] == "--show" && i + 1 < args.Length && Enum.TryParse<GameState>(args[++i], true, out var gs)) _botShow = gs;
            }
        }

        // ------------------------------------------------------------------ dev bot

        void BotInput(float dt)
        {
            _botT += dt;
            _in.Move = _botStill ? Vector2.Zero : new Vector2(MathF.Sin(_botT * 0.45f) * 0.4f, 1f);
            _in.Look = new Vector2((_botStill ? 1.2f : 0.12f) * dt, 0f);
            _in.Fire = true;
            _in.Dash = !_botStill && ((int)(_botT * 10f) % 25) == 0;
            _in.Jump = !_botStill && ((int)(_botT * 10f) % 12) == 0;
            _in.Pause = _in.Restart = _in.Quit = false;
            _in.WeaponSelect = -1;
            _in.BankSwap = false;
            _in.WeaponAbsolute = _botWeapon >= 0 ? _botWeapon : ((int)(_botT / 2.5f)) % Arsenal.Count; // cycle every weapon, both banks
            _in.WeaponCycle = 0;
            _player.Hp = Player.MaxHp; // god mode for measurement
            if (_viewer)
            {
                // Stand still, pulse attacks, cycle weapons; a short run + jump each 10 s shows the cape swing.
                float ph = _botT % 10f;
                if (_botT < 0.5f) _viewerHome = _player.Pos;
                else if (ph > 9.5f && _player.Grounded) { _player.Pos = _viewerHome; _player.Vel = Vector3.Zero; } // walk back home off-camera
                _in.Move = ph > 6f && ph < 7.6f ? new Vector2(MathF.Sin(_botT), MathF.Cos(_botT)) : Vector2.Zero;
                _in.Jump = ph > 8f && ph < 8.1f;
                _in.Dash = false;
                _in.Look = Vector2.Zero;
                _in.Fire = (_botT % 1.25f) < 0.35f;
                return;
            }
            if (_botClean)
            {
                // Aim the camera at the nearest tank and log armour-stage changes.
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < Tanks.Max; i++)
                {
                    if (!_horde.Tanks.IsAlive(i)) continue;
                    float d = Vector3.DistanceSquared(_horde.Tanks.T[i].Pos, _player.Pos);
                    if (d < bd) { bd = d; best = i; }
                }
                _in.Look = Vector2.Zero;
                _in.Fire = best >= 0;
                if (best >= 0)
                {
                    Vector3 to = _horde.Tanks.CenterOf(best) - _cam.Position;
                    _cam.Yaw = MathF.Atan2(to.X, to.Z);
                    _cam.Pitch = MathHelper.Clamp(-MathF.Asin(to.Y / to.Length()), -0.3f, 1.1f);
                    int st = _horde.Tanks.T[best].Stage;
                    if (st != _botLastStage) { Console.WriteLine($"t={_botT:F1}s tank stage -> {Tanks.StageNames[st]}"); _botLastStage = st; }
                }
                if (_horde.Tanks.Alive < _botTanks)
                {
                    if (_horde.Kills > _botTankKills) { Console.WriteLine($"t={_botT:F1}s TANK DESTROYED (kills={_horde.Kills})"); _botTankKills = _horde.Kills; _botLastStage = -1; }
                    Spawner.TrySpawn(_horde, EnemyKind.Tank, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 22f, 30f, 30f, _rng);
                }
                return;
            }
            for (int n = 0; n < 60 && _horde.Drones.Alive < 280; n++)
                Spawner.TrySpawn(_horde, EnemyKind.Drone, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 14f, 60f, 0f, _rng);
            if (_horde.Hunters.Alive < 6)
                Spawner.TrySpawn(_horde, EnemyKind.Hunter, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 18f, 35f, 12f, _rng);
            if (_horde.Glitchers.Alive < 5)
                Spawner.TrySpawn(_horde, EnemyKind.Glitcher, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 10f, 25f, 12f, _rng);
            if (_horde.Tanks.Alive < _botTanks)
                Spawner.TrySpawn(_horde, EnemyKind.Tank, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 20f, 34f, 30f, _rng);
        }

        void BotAfterDraw()
        {
            if (_botT > 3f)
            {
                _botFrames++;
                double cpu = _lastUpd + _sw.Elapsed.TotalMilliseconds;
                _botCpuSum += cpu;
                if (cpu > _botCpuMax) _botCpuMax = cpu;
            }
            else _gcStart = GC.CollectionCount(0);

            if (_shotDir != null && _botT >= _nextShot)
            {
                _nextShot += _viewer ? 1.25f : 2.5f; // one capture just after each weapon's first attack (viewer: two per weapon)
                var pp = GraphicsDevice.PresentationParameters;
                var data = new Color[pp.BackBufferWidth * pp.BackBufferHeight];
                GraphicsDevice.GetBackBufferData(data);
                using var tex = new Texture2D(GraphicsDevice, pp.BackBufferWidth, pp.BackBufferHeight);
                tex.SetData(data);
                System.IO.Directory.CreateDirectory(_shotDir);
                using var fs = System.IO.File.Create(System.IO.Path.Combine(_shotDir, $"shot_{_shotN++}_{Arsenal.Labels[_arsenal.Equipped]}.png"));
                tex.SaveAsPng(fs, pp.BackBufferWidth, pp.BackBufferHeight);
            }

            if (_botT >= _botSecs)
            {
                Console.WriteLine($"BOT frames={_botFrames} avgCpuMs={_botCpuSum / Math.Max(1, _botFrames):F2} maxCpuMs={_botCpuMax:F2} " +
                                  $"fps={_fps} drones={_horde.Drones.Alive} hunters={_horde.Hunters.Alive} glitchers={_horde.Glitchers.Alive} tanks={_horde.Tanks.Alive} " +
                                  $"kills={_horde.Kills} gc0={GC.CollectionCount(0) - _gcStart} chunks={_world.LoadedCount} " +
                                  $"visVerts={_world.VisibleVerts} player=({_player.Pos.X:F0},{_player.Pos.Y:F1},{_player.Pos.Z:F0}) " +
                                  $"os={System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
                Exit();
            }
        }

        // ------------------------------------------------------------------ window

        void OnResize(object sender, EventArgs e)
        {
            if (_graphics.IsFullScreen) return;
            var b = Window.ClientBounds;
            if (b.Width <= 0 || b.Height <= 0) return;
            if (b.Width == _graphics.PreferredBackBufferWidth && b.Height == _graphics.PreferredBackBufferHeight) return;
            _graphics.PreferredBackBufferWidth = b.Width;
            _graphics.PreferredBackBufferHeight = b.Height;
            _graphics.ApplyChanges();
        }

        void ToggleFullscreen()
        {
            if (!_graphics.IsFullScreen)
            {
                _windowedW = _graphics.PreferredBackBufferWidth;
                _windowedH = _graphics.PreferredBackBufferHeight;
                var dm = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
                _graphics.PreferredBackBufferWidth = dm.Width;
                _graphics.PreferredBackBufferHeight = dm.Height;
                _graphics.IsFullScreen = true;
            }
            else
            {
                _graphics.IsFullScreen = false;
                _graphics.PreferredBackBufferWidth = _windowedW;
                _graphics.PreferredBackBufferHeight = _windowedH;
            }
            _graphics.ApplyChanges();
            if (_in.Captured) _in.SetCaptured(this, true);
        }

        // ------------------------------------------------------------------ lifecycle

        protected override void LoadContent()
        {
            _sb = new SpriteBatch(GraphicsDevice);
            _px = new Texture2D(GraphicsDevice, 1, 1);
            _px.SetData(new[] { Color.White });

            _r = new Renderer3D(GraphicsDevice);
            _world = new World(GraphicsDevice);
            _world.LoadSync(Vector3.Zero);
            _models = new Models();
            _fx = new Feedback(_rng) { World = _world };
            _sfx = new Sfx();
            _hud = new Hud(_px, new PixelFont(_px)) { Art = LoadArt() };
            _horde.Init(_world, _fx, _sfx);
            _arsenal.Init(_player, _cam, _horde, _world, _proj, _fx, _sfx, _gun, _rng);

            Restart();
            if (!_bot && !_viewer) SetState(GameState.Title); // real players start on the title screen
        }

        /// <summary>Loads the five AI-made images (Assets/ui, copied next to the exe). A missing file just leaves that image out.</summary>
        HudArt LoadArt()
        {
            Texture2D Load(string name)
            {
                string p = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "ui", name);
                return System.IO.File.Exists(p) ? Texture2D.FromFile(GraphicsDevice, p) : null;
            }
            // The logo crop sits on a near-black square: turn dark pixels transparent (premultiplied) so it floats over the scene.
            Texture2D KeyOutBlack(Texture2D t)
            {
                if (t == null) return null;
                var px = new Color[t.Width * t.Height];
                t.GetData(px);
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    int a = Math.Clamp((Math.Max(c.R, Math.Max(c.G, c.B)) - 28) * 255 / 70, 0, 255);
                    px[i] = new Color(c.R * a / 255, c.G * a / 255, c.B * a / 255, a);
                }
                t.SetData(px);
                return t;
            }
            return new HudArt
            {
                Logo = KeyOutBlack(Load("title_logo.png")), Scene = Load("title_scene.png"), Death = Load("death_landscape.png"),
                Pause = Load("pause_landscape.png"), Medkit = Load("hp_medkit.png"),
            };
        }

        void Restart()
        {
            _world.LoadSync(Vector3.Zero);
            _player.Reset(_world);
            _player.ShowBody = _viewer;
            _cam.Reset(_player);
            _gun.Reset();
            _horde.Reset();
            _arsenal.Reset();
            _proj.Reset();
            _fires.Reset();
            _spawner.Reset();
            _fx.Reset(_player.Pos);
            _flow.Invalidate();
            _flow.Update(_world, _player.Pos);
            _runTime = 0f;
            _stateTime = 0f;
            _state = GameState.Playing;
            _in.SetCaptured(this, IsActive);
        }

        void SetState(GameState s)
        {
            _state = s;
            _stateTime = 0f;
            _in.SetCaptured(this, s == GameState.Playing);
        }

        protected override void Update(GameTime gameTime)
        {
            _sw.Restart();
            float dt = MathF.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 1f / 20f);
            _in.Update(this, dt);
            if (_bot) BotInput(dt);
            if (_bot && _botShow is GameState show && _botT >= 2f && _state == GameState.Playing)
            {
                if (show == GameState.Dead) { _player.Hp = 0; Die(); }
                else SetState(show);
            }
            if (_botShow != null && _state != GameState.Playing) _in.Restart = _in.Click = _in.Pause = false; // hold the screen
            _sfx.BeginFrame();
            _sfx.SetListener(_cam.Position, _cam.Right);
            _stateTime += dt;

            if (_in.MacQuit) { Exit(); return; }
            if (_in.Fullscreen) ToggleFullscreen();
            if (_in.Debug) _debug = !_debug;
            if (_debug && _state == GameState.Playing) DevKeys();

            _world.Update(_player.Pos);
            _flow.Update(_world, _player.Pos);

            float aspect = GraphicsDevice.Viewport.AspectRatio;
            switch (_state)
            {
                case GameState.Playing:
                    if (_in.Pause || (!IsActive && !_bot)) { SetState(GameState.Paused); _sfx.Engines(false, false, false); break; }
                    if (!_in.Captured && _in.Click) _in.SetCaptured(this, true);
                    _fx.UpdateRealtime(dt);
                    if (_fx.HitStop <= 0f) Simulate(dt);
                    _cam.Update(dt, _in, _player, _fx.Trauma, aspect, _rng, false);
                    _player.UpdateViewModel(_cam);
                    if (_viewer) _cam.Inspect(_world, _player.Pos + new Vector3(0, 1.25f, 0), _botT * 0.5f, 3.6f, 0.35f);
                    break;

                case GameState.Title:
                    if (_in.AnyConfirm || _in.Click) { Restart(); break; }
                    _cam.Update(0f, _in, _player, 0f, aspect, _rng, false);
                    _player.UpdateViewModel(_cam);
                    break;

                case GameState.Won:
                    _fx.UpdateRealtime(dt);
                    _sfx.Engines(false, false, false);
                    _cam.Update(0f, _in, _player, 0f, aspect, _rng, false);
                    if (_stateTime > 1f && (_in.Restart || _in.AnyConfirm)) Restart();
                    break;

                case GameState.Paused:
                    if (_in.Pause && IsActive) SetState(GameState.Playing);
                    else if (_in.Restart) Restart();
                    else if (_in.Quit) Exit();
                    _cam.Update(0f, _in, _player, 0f, aspect, _rng, false);
                    _player.UpdateViewModel(_cam);
                    break;

                case GameState.Dead:
                    _fx.UpdateRealtime(dt);
                    _sfx.Engines(false, false, false);
                    if (_fx.HitStop <= 0f)
                    {
                        _player.Update(dt, _in, _cam, _world, _sfx);
                        _horde.Update(dt, _player, _flow, _proj, _fires, Vector3.Zero, 0f, _rng);
                        _fires.Update(dt, _player, _horde, _fx, Vector3.Zero, 0f);
                        _proj.Update(dt, _world, _player, _horde, _fx, _sfx, Vector3.Zero, 0f);
                        _fx.Update(dt, _cam.Position);
                    }
                    _cam.Update(dt, _in, _player, _fx.Trauma, aspect, _rng, true);
                    if (_stateTime > 1f && (_in.Restart || _in.AnyConfirm)) Restart();
                    break;
            }
            if (_fx.PendingHurtSound) { _fx.PendingHurtSound = false; _sfx.Hurt(); }

            base.Update(gameTime);
            _lastUpd = _sw.Elapsed.TotalMilliseconds;
            _updMs = _updMs * 0.9 + _lastUpd * 0.1;
        }

        /// <summary>Dev-only shortcuts (F3 overlay on): F5 = +5 minutes, F6 = spawn Hunter-Killer, F7 = spawn Glitcher.</summary>
        void DevKeys()
        {
            float tm = _runTime / 60f;
            if (_in.DevTime) _runTime += 300f;
            float ahead = MathHelper.PiOver2 - _cam.Yaw; // ring angle in front of the camera
            if (_in.DevHunter)
                Spawner.TrySpawn(_horde, EnemyKind.Hunter, _flow, _player.Pos, ahead, 0.4f, 16f, 22f, tm, _rng);
            if (_in.DevGlitcher)
                Spawner.TrySpawn(_horde, EnemyKind.Glitcher, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3f, 8f, 12f, tm, _rng);
            if (_in.DevTank)
                Spawner.TrySpawn(_horde, EnemyKind.Tank, _flow, _player.Pos, ahead, 0.5f, 24f, 32f, MathF.Max(tm, 30f), _rng);
        }

        void Simulate(float dt)
        {
            _runTime += dt;
            _time += dt;
            _player.Update(dt, _in, _cam, _world, _sfx);
            _horde.Tanks.PushOut(ref _player.Pos, Player.Radius); // tanks are solid
            _gun.Update(dt);
            _arsenal.Update(dt, _in);

            if (_player.OnSlag)
            {
                _fx.HurtFlash = MathF.Max(_fx.HurtFlash, 0.6f);
                _slagSfxTimer -= dt;
                if (_slagSfxTimer <= 0f) { _slagSfxTimer = 0.35f; _sfx.Hurt(); _fx.AddShake(0.12f); }
            }

            Vector3 sc = _arsenal.ShieldCenter;
            float sr = _arsenal.ShieldR;
            _horde.Update(dt, _player, _flow, _proj, _fires, sc, sr, _rng);
            _fires.Update(dt, _player, _horde, _fx, sc, sr);
            if (_fires.PlayerBurning)
            {
                _fx.HurtFlash = MathF.Max(_fx.HurtFlash, 0.6f);
                _burnSfxTimer -= dt;
                if (_burnSfxTimer <= 0f) { _burnSfxTimer = 0.4f; _sfx.Hurt(); }
            }
            _proj.Update(dt, _world, _player, _horde, _fx, _sfx, sc, sr);
            if (_player.Hp <= 0f && !_player.Dead) Die();

            if (!_botClean && !_viewer) _spawner.Update(dt, _runTime, _horde, _player, _flow, _rng);
            if (!_bot && !_viewer && !_player.Dead && _runTime >= Tuning.SurviveSeconds) { SetState(GameState.Won); _sfx.Engines(false, false, false); }
            _fx.Update(dt, _cam.Position);

            float tMin = _cam.Boom * 0.9f;
            float tWorld = _world.Raycast(_cam.Position, _cam.Forward, tMin, _gun.Range);
            _aimOnEnemy = _horde.Raycast(_cam.Position, _cam.Forward, tMin, tWorld, out _, out _, out _);
        }

        void Die()
        {
            _player.Dead = true;
            _player.Hp = 0f;
            _fx.PlayerDeath(_player.Pos);
            _fx.AddShake(0.9f);
            _fx.HitStop = 0.15f;
            _sfx.Death();
            SetState(GameState.Dead);
        }

        protected override void Draw(GameTime gameTime)
        {
            _sw.Restart();
            var gd = GraphicsDevice;
            gd.Clear(Renderer3D.FogColor);

            _r.Begin(_cam.View, _cam.Projection, _cam.Position);
            _r.DrawSky();

            _world.Cull(_cam.View * _cam.Projection, _cam.Position, Renderer3D.FogEnd + 8f);
            _r.SetLit();
            _world.DrawLit(_r);
            _player.Draw(_r.Lit, _r.Glow, _models, _time);
            _horde.Draw(_r.Lit, _r.Glow, _models, _cam.Position, _time);
            _fires.Draw(_r.Glow, _models, _time);
            _fx.Draw(_r.Lit, _r.Glow, _models);
            _gun.Draw(_r.Glow, _models);
            _proj.Draw(_r.Lit, _r.Glow, _models, _time);
            _arsenal.Draw(_r.Glow, _models, _time);
            int verts = _r.Lit.Count + _r.Glow.Count + _world.VisibleVerts;
            _r.FlushLit();

            _r.SetGlow();
            _world.DrawGlow(_r);
            _r.FlushGlow();

            // First-person hands + weapon, drawn last over a cleared depth buffer.
            if (!_player.ShowBody && !_player.Dead)
            {
                _r.BeginViewModel(_cam.ViewModelProjection);
                _player.DrawViewModel(_r.Lit, _r.Glow, _models, _time);
                _r.SetLit();
                _r.FlushLit();
                _r.SetGlow();
                _r.FlushGlow();
                _r.EndViewModel();
            }

            var info = new HudInfo
            {
                State = _state,
                Hp = _player.Hp,
                MaxHp = Player.MaxHp,
                RunTime = _runTime,
                StateTime = _stateTime,
                HurtFlash = _fx.HurtFlash,
                DashReady = MathHelper.Clamp(1f - _player.DashCd / Player.DashCooldown, 0f, 1f),
                Kills = _horde.Kills,
                Enemies = _horde.Alive,
                Hunters = _horde.Hunters.Alive,
                Glitchers = _horde.Glitchers.Alive,
                Tanks = _horde.Tanks.Alive,
                TankStage = _horde.Tanks.Nearest(_player.Pos, 45f, out int tStage, out float tFrac) ? tStage + 1 : 0,
                TankFrac = tFrac,
                Particles = _fx.ActiveParticles,
                Verts = verts,
                Chunks = _world.VisibleCount,
                Gc = GC.CollectionCount(0),
                AimOnEnemy = _aimOnEnemy,
                Captured = _in.Captured,
                Gamepad = _in.GamepadActive,
                Debug = _debug,
                Fps = _fps,
                UpdMs = (float)_updMs,
                DrawMs = (float)_drawMs,
                Equipped = _arsenal.Equipped,
                Cooldowns = _arsenal.Cd,
                ShieldTime = _arsenal.ShieldTime,
                Glitch = _fx.Glitch,
            };
            _sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
            _hud.Draw(_sb, gd.Viewport.Width, gd.Viewport.Height, in info);
            _sb.End();

            base.Draw(gameTime);

            _drawMs = _drawMs * 0.9 + _sw.Elapsed.TotalMilliseconds * 0.1;
            if (_bot) BotAfterDraw();
            _frames++;
            _fpsTimer += gameTime.ElapsedGameTime.TotalSeconds;
            if (_fpsTimer >= 1.0)
            {
                _fps = _frames;
                _frames = 0;
                _fpsTimer -= 1.0;
            }
        }
    }
}
