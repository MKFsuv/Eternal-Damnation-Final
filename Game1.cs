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
        readonly ChaseCamera _cam = new();
        readonly Player _player = new();
        readonly Weapon _gun = new();
        readonly Drones _drones = new();
        readonly Spawner _spawner = new();
        readonly Random _rng = new(12345);
        Feedback _fx;
        Sfx _sfx;
        Hud _hud;

        GameState _state;
        float _runTime, _stateTime, _slagSfxTimer;
        int _kills;
        bool _debug, _aimOnEnemy;
        int _windowedW = 1280, _windowedH = 720;

        readonly Stopwatch _sw = new();
        double _updMs, _drawMs, _fpsTimer;
        int _frames, _fps;

        // Dev harness: `dotnet run -- --bot [--shots <dir>] [--secs N]` autoplays with ~300 drones,
        // saves screenshots, prints CPU frame timings + GC counts, then exits. Same on Windows and macOS.
        readonly bool _bot;
        readonly string _shotDir;
        readonly float _botSecs = 20f;
        float _botT, _nextShot = 0.5f;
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
            }
        }

        // ------------------------------------------------------------------ dev bot

        void BotInput(float dt)
        {
            _botT += dt;
            _in.Move = new Vector2(MathF.Sin(_botT * 0.45f) * 0.4f, 1f);
            _in.Look = new Vector2(0.12f * dt, 0f); // long, gently curving run → crosses many chunks (streaming test)
            _in.Fire = true;
            _in.Dash = ((int)(_botT * 10f) % 25) == 0;
            _in.Jump = ((int)(_botT * 10f) % 12) == 0;
            _in.Pause = _in.Restart = _in.Quit = false;
            _player.Hp = Player.MaxHp; // god mode for measurement
            for (int n = 0; n < 60 && _drones.Alive < 300; n++)
                Spawner.TrySpawn(_drones, _flow, _player.Pos, _rng.NextSingle() * MathHelper.TwoPi, 3.14f, 14f, 60f, 1f, 7f, 6f, _rng);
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
                _nextShot += 5f;
                var pp = GraphicsDevice.PresentationParameters;
                var data = new Color[pp.BackBufferWidth * pp.BackBufferHeight];
                GraphicsDevice.GetBackBufferData(data);
                using var tex = new Texture2D(GraphicsDevice, pp.BackBufferWidth, pp.BackBufferHeight);
                tex.SetData(data);
                System.IO.Directory.CreateDirectory(_shotDir);
                using var fs = System.IO.File.Create(System.IO.Path.Combine(_shotDir, $"shot_{_shotN++}.png"));
                tex.SaveAsPng(fs, pp.BackBufferWidth, pp.BackBufferHeight);
            }

            if (_botT >= _botSecs)
            {
                Console.WriteLine($"BOT frames={_botFrames} avgCpuMs={_botCpuSum / Math.Max(1, _botFrames):F2} maxCpuMs={_botCpuMax:F2} " +
                                  $"fps={_fps} drones={_drones.Alive} kills={_kills} gc0={GC.CollectionCount(0) - _gcStart} " +
                                  $"gc1={GC.CollectionCount(1)} gc2={GC.CollectionCount(2)} chunks={_world.LoadedCount} visChunks={_world.VisibleCount} " +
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
            _hud = new Hud(_px, new PixelFont(_px));

            Restart();
        }

        void Restart()
        {
            _world.LoadSync(Vector3.Zero);
            _player.Reset(_world);
            _cam.Reset(_player, _world);
            _gun.Reset();
            _drones.Reset();
            _spawner.Reset();
            _fx.Reset(_player.Pos);
            _flow.Invalidate();
            _flow.Update(_world, _player.Pos);
            _runTime = 0f;
            _stateTime = 0f;
            _kills = 0;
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
            _sfx.BeginFrame();
            _stateTime += dt;

            if (_in.MacQuit) { Exit(); return; }
            if (_in.Fullscreen) ToggleFullscreen();
            if (_in.Debug) _debug = !_debug;

            _world.Update(_player.Pos);
            _flow.Update(_world, _player.Pos);

            float aspect = GraphicsDevice.Viewport.AspectRatio;
            switch (_state)
            {
                case GameState.Playing:
                    if (_in.Pause || (!IsActive && !_bot)) { SetState(GameState.Paused); break; }
                    if (!_in.Captured && _in.Click) _in.SetCaptured(this, true);
                    _fx.UpdateRealtime(dt);
                    if (_fx.HitStop <= 0f) Simulate(dt);
                    _cam.Update(dt, _in, _player, _world, _fx.Trauma, aspect, _rng, false);
                    break;

                case GameState.Paused:
                    if (_in.Pause && IsActive) SetState(GameState.Playing);
                    else if (_in.Restart) Restart();
                    else if (_in.Quit) Exit();
                    _cam.Update(0f, _in, _player, _world, 0f, aspect, _rng, false);
                    break;

                case GameState.Dead:
                    _fx.UpdateRealtime(dt);
                    if (_fx.HitStop <= 0f)
                    {
                        _player.Update(dt, _in, _cam, _world, _sfx);
                        _drones.Update(dt, _player, _world, _flow, _fx);
                        _fx.Update(dt, _cam.Focus);
                    }
                    _cam.Update(dt, _in, _player, _world, _fx.Trauma, aspect, _rng, true);
                    if (_stateTime > 1f && (_in.Restart || _in.AnyConfirm)) Restart();
                    break;
            }
            if (_fx.PendingHurtSound) { _fx.PendingHurtSound = false; _sfx.Hurt(); }

            base.Update(gameTime);
            _lastUpd = _sw.Elapsed.TotalMilliseconds;
            _updMs = _updMs * 0.9 + _lastUpd * 0.1;
        }

        void Simulate(float dt)
        {
            _runTime += dt;
            _player.Update(dt, _in, _cam, _world, _sfx);
            _gun.Update(dt);
            if (_in.Fire) TryShoot();

            if (_player.OnSlag)
            {
                _fx.HurtFlash = MathF.Max(_fx.HurtFlash, 0.6f);
                _slagSfxTimer -= dt;
                if (_slagSfxTimer <= 0f) { _slagSfxTimer = 0.35f; _sfx.Hurt(); _fx.AddShake(0.12f); }
            }

            _drones.Update(dt, _player, _world, _flow, _fx);
            if (_player.Hp <= 0f && !_player.Dead) Die();

            _spawner.Update(dt, _runTime, _drones, _player, _flow, _rng);
            _fx.Update(dt, _cam.Focus);

            float tMin = _cam.Boom * 0.9f;
            float tWorld = _world.Raycast(_cam.Position, _cam.Forward, tMin, _gun.Range);
            _aimOnEnemy = _drones.Raycast(_cam.Position, _cam.Forward, tMin, tWorld, out _) >= 0;
        }

        void TryShoot()
        {
            if (!_gun.Ready || _player.Dead) return;
            Vector3 o = _cam.Position;
            Vector3 up = Vector3.Cross(_cam.Right, _cam.Forward);
            Vector3 dir = Vector3.Normalize(_cam.Forward
                + _cam.Right * ((_rng.NextSingle() * 2f - 1f) * _gun.Spread)
                + up * ((_rng.NextSingle() * 2f - 1f) * _gun.Spread));

            float tMin = _cam.Boom * 0.9f;
            float tWorld = _world.Raycast(o, dir, tMin, _gun.Range); // walls, decks and cliffs stop bullets
            int hit = _drones.Raycast(o, dir, tMin, tWorld, out float t);
            Vector3 end = o + dir * (hit >= 0 ? t : tWorld);

            if (hit >= 0)
            {
                Vector3 pos = _drones.D[hit].Pos + new Vector3(0, Drones.Hover, 0);
                _fx.Impact(end, true);
                if (_drones.Hit(hit, _gun.Damage, new Vector3(dir.X, 0, dir.Z) * 3f)) OnKill(pos, dir);
            }
            else if (tWorld < _gun.Range)
            {
                _fx.Impact(end, false);
            }

            _gun.OnFired(_player.MuzzleWorld, end, dir, _rng);
            _player.OnShot();
            _sfx.Shot();
            _fx.AddShake(0.05f);
        }

        void OnKill(Vector3 pos, Vector3 dir)
        {
            _kills++;
            _fx.DroneDeath(pos, dir);
            _fx.RequestHitStop(0.04f);
            _fx.AddShake(0.22f);
            _sfx.Kill(pos, _cam.Position, _cam.Right);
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
            _player.Draw(_r.Lit, _models);
            _drones.Draw(_r.Lit, _r.Glow, _models, _cam.Position);
            _fx.Draw(_r.Lit, _r.Glow, _models);
            _gun.Draw(_r.Glow, _models);
            int verts = _r.Lit.Count + _r.Glow.Count + _world.VisibleVerts;
            _r.FlushLit();

            _r.SetGlow();
            _world.DrawGlow(_r);
            _r.FlushGlow();

            var info = new HudInfo
            {
                State = _state,
                Hp = _player.Hp,
                MaxHp = Player.MaxHp,
                RunTime = _runTime,
                StateTime = _stateTime,
                HurtFlash = _fx.HurtFlash,
                DashReady = MathHelper.Clamp(1f - _player.DashCd / Player.DashCooldown, 0f, 1f),
                Kills = _kills,
                Enemies = _drones.Alive,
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
