using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Eternal_Damnation_Final;

/// <summary>
/// One action layer over keyboard + mouse and gamepad, identical on Windows and macOS (DesktopGL/SDL).
/// Mouse look uses re-centred deltas while captured.
/// </summary>
public sealed class InputMap
{
    KeyboardState _k, _pk;
    MouseState _m, _pm;
    GamePadState _g, _pg;
    bool _skipDelta;

    public Vector2 Move;   // x = strafe right, y = forward
    public Vector2 Look;   // radians this frame: x = yaw right, y = pitch down
    public float Zoom;
    public bool Fire, Jump, Dash, Pause, Fullscreen, Debug, Restart, Quit, Click, MacQuit;
    public bool Captured { get; private set; }
    public bool GamepadActive { get; private set; }

    public float MouseSensitivity = 0.0024f, StickSensitivity = 3.2f;

    public void SetCaptured(Game game, bool on)
    {
        Captured = on;
        game.IsMouseVisible = !on;
        if (on)
        {
            var b = game.Window.ClientBounds;
            Mouse.SetPosition(b.Width / 2, b.Height / 2);
            _skipDelta = true;
        }
    }

    public void Update(Game game, float dt)
    {
        _pk = _k; _pm = _m; _pg = _g;
        _k = Keyboard.GetState();
        _m = Mouse.GetState();
        _g = GamePad.GetState(PlayerIndex.One);

        // --- movement ---
        Vector2 mv = Vector2.Zero;
        if (_k.IsKeyDown(Keys.W) || _k.IsKeyDown(Keys.Up)) mv.Y += 1;
        if (_k.IsKeyDown(Keys.S) || _k.IsKeyDown(Keys.Down)) mv.Y -= 1;
        if (_k.IsKeyDown(Keys.D) || _k.IsKeyDown(Keys.Right)) mv.X += 1;
        if (_k.IsKeyDown(Keys.A) || _k.IsKeyDown(Keys.Left)) mv.X -= 1;
        Look = Vector2.Zero;
        Zoom = 0f;

        if (_g.IsConnected)
        {
            Vector2 ls = _g.ThumbSticks.Left, rs = _g.ThumbSticks.Right;
            if (ls.LengthSquared() > 0.01f || rs.LengthSquared() > 0.01f) GamepadActive = true;
            mv += ls;
            Look += new Vector2(rs.X, -rs.Y) * StickSensitivity * dt;
            if (_g.IsButtonDown(Buttons.DPadUp)) Zoom -= 8f * dt;
            if (_g.IsButtonDown(Buttons.DPadDown)) Zoom += 8f * dt;
        }
        if (mv.LengthSquared() > 1f) mv.Normalize();
        Move = mv;

        // --- mouse look (re-centred) ---
        if (Captured && game.IsActive)
        {
            var b = game.Window.ClientBounds;
            int cx = b.Width / 2, cy = b.Height / 2;
            if (!_skipDelta)
            {
                int dx = _m.X - cx, dy = _m.Y - cy;
                if (dx != 0 || dy != 0) GamepadActive = false;
                Look += new Vector2(dx, dy) * MouseSensitivity;
            }
            _skipDelta = false;
            Mouse.SetPosition(cx, cy);
        }
        int wheel = _m.ScrollWheelValue - _pm.ScrollWheelValue;
        if (wheel != 0) Zoom -= wheel / 120f * 0.8f;

        // --- actions ---
        bool cmd = _k.IsKeyDown(Keys.LeftWindows) || _k.IsKeyDown(Keys.RightWindows); // SDL maps Cmd here on macOS
        bool alt = _k.IsKeyDown(Keys.LeftAlt) || _k.IsKeyDown(Keys.RightAlt);
        bool ctrl = _k.IsKeyDown(Keys.LeftControl) || _k.IsKeyDown(Keys.RightControl);

        Fire = (Captured && _m.LeftButton == ButtonState.Pressed) || _g.Triggers.Right > 0.35f;
        Click = _m.LeftButton == ButtonState.Pressed && _pm.LeftButton == ButtonState.Released;
        Jump = KP(Keys.Space) || BP(Buttons.A);
        Dash = KP(Keys.LeftShift) || KP(Keys.RightShift) || BP(Buttons.B) || BP(Buttons.LeftShoulder) || BP(Buttons.RightShoulder);
        Pause = KP(Keys.Escape) || KP(Keys.P) || BP(Buttons.Start);
        Restart = KP(Keys.R) || BP(Buttons.Y);
        Quit = KP(Keys.Q) || BP(Buttons.Back);
        Debug = KP(Keys.F3);
        Fullscreen = KP(Keys.F11) || (alt && KP(Keys.Enter)) || (cmd && ctrl && KP(Keys.F));
        MacQuit = OperatingSystem.IsMacOS() && cmd && KP(Keys.Q);
    }

    public bool AnyConfirm => KP(Keys.Enter) || KP(Keys.Space) || BP(Buttons.A) || BP(Buttons.Start);

    bool KP(Keys k) => _k.IsKeyDown(k) && !_pk.IsKeyDown(k);
    bool BP(Buttons b) => _g.IsConnected && _g.IsButtonDown(b) && !_pg.IsButtonDown(b);
}
