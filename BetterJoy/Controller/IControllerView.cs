using BetterJoy.Hardware.SubCommand;

namespace BetterJoy.Controller;

/// <summary>
/// Port for the WinForms UI surface (ADR-006, slice 5): the callbacks the
/// controller/adapter needs from the UI. <see cref="Forms.MainForm"/> is the
/// concrete adapter; this lets the controller pipeline be exercised without a
/// live form (battery/tooltip/controller-list notifications and calibration
/// access).
/// </summary>
public interface IControllerView
{
    /// <summary>Whether the UI exposes user stick/motion calibration.</summary>
    bool AllowCalibration { get; }

    short[]? ActiveCalibrationMotionData(string serialOrMac);

    ushort[]? ActiveCaliSticksData(string serialOrMac);

    void Tooltip(string message);

    void SetBatteryColor(Joycon controller, BatteryLevel batteryLevel);

    void SetCharging(Joycon controller, bool charging);

    void AddController(Joycon controller);

    void RemoveController(Joycon controller);

    void JoinJoycon(Joycon controller, Joycon other);

    void SplitJoycon(Joycon controller, Joycon other);

    /// <summary>Primary screen size, used for the gyro-mouse reset (replaces Screen.PrimaryScreen).</summary>
    bool TryGetPrimaryScreenSize(out int width, out int height);
}
