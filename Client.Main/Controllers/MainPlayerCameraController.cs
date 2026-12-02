using Client.Main.Graphics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;

namespace Client.Main.Controllers;

internal sealed class MainPlayerCameraController
{
    private const int MiddleMouseDragThresholdPixels = 3;

    private float _currentCameraDistance = Constants.DEFAULT_CAMERA_DISTANCE;
    private float _targetCameraDistance = Constants.DEFAULT_CAMERA_DISTANCE;
    private int _previousScrollValue;
    private bool _mouseScrollToZoom = true;
    private float _cameraYaw = Constants.DEFAULT_CAMERA_YAW;
    private float _cameraPitch = Constants.DEFAULT_CAMERA_PITCH;
    private float _targetCameraPitch = Constants.DEFAULT_CAMERA_PITCH;
    private float _appliedHeightPercent = float.NaN;
    private float _appliedDistancePercent = float.NaN;
    private int _middleMouseTravel;

    private static readonly float LowCameraPitch = MathHelper.ToRadians(156f);
    private static readonly float HighCameraPitch = MathHelper.ToRadians(112f);

    private static float ComputePitchFromPercent(float percent)
    {
        float p = MathHelper.Clamp(percent, 0f, 100f);
        if (p <= 50f)
            return MathHelper.Lerp(LowCameraPitch, Constants.DEFAULT_CAMERA_PITCH, p / 50f);
        return MathHelper.Lerp(Constants.DEFAULT_CAMERA_PITCH, HighCameraPitch, (p - 50f) / 50f);
    }

    private static float ComputeDistanceFromPercent(float percent)
    {
        float scale = MathHelper.Clamp(percent, 50f, 135f) / 100f;
        return MathHelper.Clamp(
            Constants.DEFAULT_CAMERA_DISTANCE * scale,
            Constants.MIN_CAMERA_DISTANCE,
            Constants.MAX_CAMERA_DISTANCE);
    }

    // Showcase view while the inventory is open in a safe zone: the camera comes down to half the hero's height, level
    // with them, far enough to frame them from head to toe, with the hero moved to the left of the screen so the window
    // on the right does not cover them. Blends in and out.
    private const float ShowcaseDistance = 560f;
    private static readonly float ShowcasePitch = MathHelper.ToRadians(176f); // almost level with the hero
    private const float ShowcaseHeight = 95f;   // half of the character
    private const float ShowcaseSideOffset = 125f;
    private const float ShowcaseBlendSpeed = 3.5f;
    private float _showcase;

    /// <summary>When true the camera blends into the showcase view; the player's own zoom and angle come back after.</summary>
    public bool Showcase { get; set; }

    /// <summary>How far the showcase view is blended in (0..1).</summary>
    public float ShowcaseBlend => _showcase;

    /// <summary>Horizontal direction from the hero towards the camera (unit length).</summary>
    public Vector2 TowardCamera
    {
        get
        {
            float pitch = MathHelper.Lerp(_cameraPitch, ShowcasePitch, _showcase);
            var v = new Vector2(MathF.Cos(pitch) * MathF.Sin(_cameraYaw), MathF.Cos(pitch) * MathF.Cos(_cameraYaw));
            return v.LengthSquared() > 1e-6f ? Vector2.Normalize(v) : Vector2.UnitY;
        }
    }

    public bool MouseScrollToZoom
    {
        get => _mouseScrollToZoom;
        set => _mouseScrollToZoom = value;
    }

    public void Initialize()
    {
        _previousScrollValue = MuGame.Instance.Mouse.ScrollWheelValue;
        ResetToDefault(immediateDistance: true);
        _middleMouseTravel = 0;
    }

    public void Update(GameTime gameTime)
    {
        float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Live-sync user camera height / distance sliders from Settings without fighting mouse zoom/drag.
        if (float.IsNaN(_appliedHeightPercent) || MathF.Abs(Constants.CAMERA_HEIGHT_PERCENT - _appliedHeightPercent) > 0.01f)
        {
            _appliedHeightPercent = Constants.CAMERA_HEIGHT_PERCENT;
            _targetCameraPitch = ComputePitchFromPercent(_appliedHeightPercent);
        }

        if (float.IsNaN(_appliedDistancePercent) || MathF.Abs(Constants.CAMERA_DISTANCE_PERCENT - _appliedDistancePercent) > 0.01f)
        {
            _appliedDistancePercent = Constants.CAMERA_DISTANCE_PERCENT;
            _targetCameraDistance = ComputeDistanceFromPercent(_appliedDistancePercent);
        }

        // Exponential approach: the same zoom feel at any frame rate (a plain lerp by speed * dt depends on it).
        _currentCameraDistance = MathHelper.Lerp(
            _currentCameraDistance,
            _targetCameraDistance,
            1f - MathF.Exp(-Constants.ZOOM_SPEED * deltaTime));

        _cameraPitch = MathHelper.Lerp(
            _cameraPitch,
            _targetCameraPitch,
            1f - MathF.Exp(-8f * deltaTime));

        float blendTarget = Showcase ? 1f : 0f;
        _showcase = _showcase < blendTarget
            ? Math.Min(blendTarget, _showcase + ShowcaseBlendSpeed * deltaTime)
            : Math.Max(blendTarget, _showcase - ShowcaseBlendSpeed * deltaTime);

        var mouse = MuGame.Instance.Mouse;
        var previousMouse = MuGame.Instance.PrevMouseState;

        if (MouseScrollToZoom && _showcase <= 0f)
        {
            int scrollDelta = mouse.ScrollWheelValue - _previousScrollValue;
            if (scrollDelta != 0)
            {
                float zoomChange = -scrollDelta * Constants.ZOOM_SPEED;
                _targetCameraDistance = MathHelper.Clamp(
                    _targetCameraDistance + zoomChange,
                    Constants.MIN_CAMERA_DISTANCE,
                    Constants.MAX_CAMERA_DISTANCE);
            }
        }

        _previousScrollValue = mouse.ScrollWheelValue;

        bool middlePressed = mouse.MiddleButton == ButtonState.Pressed;
        bool middleWasPressed = previousMouse.MiddleButton == ButtonState.Pressed;

        if (middlePressed && !middleWasPressed)
        {
            _middleMouseTravel = 0;
        }

        if (middlePressed)
        {
            int deltaX = mouse.X - previousMouse.X;
            int deltaY = mouse.Y - previousMouse.Y;

            if (deltaX != 0 || deltaY != 0)
            {
                _middleMouseTravel += Math.Abs(deltaX) + Math.Abs(deltaY);
                _cameraYaw = MathHelper.WrapAngle(
                    _cameraYaw - deltaX * Constants.ROTATION_SENSITIVITY);
                _cameraPitch = MathHelper.Clamp(
                    _cameraPitch - deltaY * Constants.ROTATION_SENSITIVITY,
                    Constants.MIN_PITCH,
                    Constants.MAX_PITCH);
                _targetCameraPitch = _cameraPitch;
            }
        }

        if (!middlePressed && middleWasPressed)
        {
            // A click resets the complete view. A drag keeps the new yaw, pitch and zoom.
            if (_middleMouseTravel < MiddleMouseDragThresholdPixels)
                ResetToDefault(immediateDistance: true);

            _middleMouseTravel = 0;
        }
    }

    // The followed point comes straight from the terrain height under the hero, which steps from triangle to
    // triangle; the camera follows its height smoothly (the hero's own height is smoothed the same way), so walking
    // over uneven ground does not shake the view. Big jumps (teleport, map change) are taken at once.
    private const float HeightFollowRate = 16f;
    private const float HeightSnapDistance = 250f;
    private float _smoothedHeight = float.NaN;
    private float _heightFrom;
    private int _heightFrame = int.MinValue;

    private float SmoothHeight(float height)
    {
        if (!Constants.SMOOTH_CAMERA_HEIGHT || float.IsNaN(_smoothedHeight) || MathF.Abs(height - _smoothedHeight) > HeightSnapDistance)
        {
            _smoothedHeight = _heightFrom = height;
            _heightFrame = MuGame.FrameIndex;
            return height;
        }

        // Apply can run more than once per frame: advance once, from the height the frame started with.
        if (_heightFrame != MuGame.FrameIndex)
        {
            _heightFrame = MuGame.FrameIndex;
            _heightFrom = _smoothedHeight;
        }

        float deltaTime = (float)(MuGame.Instance?.GameTime?.ElapsedGameTime.TotalSeconds ?? 0.016);
        _smoothedHeight = MathHelper.Lerp(_heightFrom, height, 1f - MathF.Exp(-HeightFollowRate * deltaTime));
        return _smoothedHeight;
    }

    // Lightweight damped combat micro-shake (Crit / Excellent / Double hits)
    private static float _shakeIntensity;
    private static float _shakeRemaining;
    private static float _shakeDuration;

    public static void TriggerCombatShake(float intensity, float durationSeconds = 0.085f)
    {
        if (intensity <= 0f || durationSeconds <= 0f)
            return;

        if (intensity >= _shakeIntensity || _shakeRemaining <= 0f)
        {
            _shakeIntensity = MathF.Min(intensity, 7.5f);
            _shakeDuration = MathF.Max(durationSeconds, 0.04f);
            _shakeRemaining = _shakeDuration;
        }
    }

    public void Apply(Vector3 target)
    {
        target.Z = SmoothHeight(target.Z);

        // Smoothstep so the move starts and ends gently.
        float blend = _showcase * _showcase * (3f - 2f * _showcase);
        float distance = MathHelper.Lerp(_currentCameraDistance, ShowcaseDistance, blend);
        float pitch = MathHelper.Lerp(_cameraPitch, ShowcasePitch, blend);

        float x = distance * MathF.Cos(pitch) * MathF.Sin(_cameraYaw);
        float y = distance * MathF.Cos(pitch) * MathF.Cos(_cameraYaw);
        float z = distance * MathF.Sin(pitch);

        if (blend > 0f)
        {
            // Screen-right in the ground plane: perpendicular to the horizontal view direction.
            var toCamera = new Vector2(x, y);
            var right = toCamera.LengthSquared() > 1f ? Vector2.Normalize(new Vector2(-toCamera.Y, toCamera.X)) : Vector2.Zero;
            target += new Vector3(right * (ShowcaseSideOffset * blend), ShowcaseHeight * blend);
        }

        if (_shakeRemaining > 0f && blend < 0.05f)
        {
            float dt = (float)(MuGame.Instance?.GameTime?.ElapsedGameTime.TotalSeconds ?? 0.016);
            _shakeRemaining = MathF.Max(0f, _shakeRemaining - dt);
            float t = _shakeDuration > 0f ? (_shakeRemaining / _shakeDuration) : 0f;
            float amp = _shakeIntensity * t * t;
            if (amp > 0.05f)
            {
                float phase = _shakeRemaining * 165f;
                target.X += MathF.Sin(phase) * amp;
                target.Y += MathF.Cos(phase * 1.37f) * amp;
                target.Z += MathF.Sin(phase * 0.83f) * (amp * 0.45f);
            }
        }

        var cameraPosition = target + new Vector3(x, y, z);

        Camera.Instance.FOV = 35 * Constants.FOV_SCALE;
        Camera.Instance.Position = cameraPosition;
        Camera.Instance.Target = target;
    }

    private void ResetToDefault(bool immediateDistance)
    {
        _cameraYaw = Constants.DEFAULT_CAMERA_YAW;
        _appliedHeightPercent = Constants.CAMERA_HEIGHT_PERCENT;
        _appliedDistancePercent = Constants.CAMERA_DISTANCE_PERCENT;
        _cameraPitch = ComputePitchFromPercent(_appliedHeightPercent);
        _targetCameraPitch = _cameraPitch;
        _targetCameraDistance = ComputeDistanceFromPercent(_appliedDistancePercent);

        if (immediateDistance)
            _currentCameraDistance = _targetCameraDistance;
    }
}
