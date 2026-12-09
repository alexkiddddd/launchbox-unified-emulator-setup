using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.LaunchBox;

internal static class WindowsSdl2
{
    private const uint GameControllerSubsystem = 0x00002000;
    private const int SwitchPro = 5;
    private const int SwitchJoyConPair = 13;
    private const int RetroArchPortCount = 16;
    private const string FaceButtonLabels = "SDL_GAMECONTROLLER_USE_BUTTON_LABELS";

    internal static SdlGamepad? ReadGamepad(string emulatorPath)
    {
        var directory = Path.GetDirectoryName(emulatorPath);
        if (string.IsNullOrEmpty(directory))
            return null;
        var library = Path.Combine(directory, "SDL2.dll");
        if (!File.Exists(library) || !NativeLibrary.TryLoad(library, out var module))
            return null;

        try
        {
            var initialize = Resolve<Initialize>("SDL_InitSubSystem");
            var quit = Resolve<Quit>("SDL_QuitSubSystem");
            var countJoysticks = Resolve<CountJoysticks>("SDL_NumJoysticks");
            var isGameController = Resolve<ControllerIndex>("SDL_IsGameController");
            var controllerType = Resolve<ControllerIndex>("SDL_GameControllerTypeForIndex");
            var hintBoolean = Resolve<HintBoolean>("SDL_GetHintBoolean");
            if (initialize(GameControllerSubsystem) != 0)
                return null;

            try
            {
                var count = Math.Min(countJoysticks(), RetroArchPortCount);
                for (var index = 0; index < count; index++)
                {
                    if (isGameController(index) == 0)
                        continue;
                    var nintendo = controllerType(index) is SwitchPro or SwitchJoyConPair;
                    return new SdlGamepad(index, nintendo && hintBoolean(FaceButtonLabels, 1) != 0);
                }
                return null;
            }
            finally
            {
                quit(GameControllerSubsystem);
            }
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            NativeLibrary.Free(module);
        }

        T Resolve<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
    }

    /// <summary>Loads the emulator's SDL2 for Big Box menu navigation; null when unavailable.</summary>
    internal static MenuPad? LoadMenuPad(string emulatorPath)
    {
        var directory = Path.GetDirectoryName(emulatorPath);
        if (string.IsNullOrEmpty(directory))
            return null;
        var library = Path.Combine(directory, "SDL2.dll");
        if (!File.Exists(library) || !NativeLibrary.TryLoad(library, out var module))
            return null;
        try
        {
            var pad = new MenuPad(module);
            if (pad.Initialize())
                return pad;
            pad.Dispose();
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            NativeLibrary.Free(module);
            return null;
        }
    }

    /// <summary>
    /// Keeps the first SDL game controller that is not an XInput device open (XInput pads already reach
    /// Big Box directly) and reopens one when it is plugged in later. Use from a single thread.
    /// </summary>
    internal sealed class MenuPad : IDisposable
    {
        private const int ButtonCount = 21;
        private const byte XInputMarker = (byte)'x';
        private readonly nint module;
        private readonly Initialize initialize;
        private readonly Quit quit;
        private readonly CountJoysticks countJoysticks;
        private readonly ControllerIndex isGameController;
        private readonly ControllerIndex controllerType;
        private readonly DeviceGuid deviceGuid;
        private readonly HintBoolean hintBoolean;
        private readonly OpenController open;
        private readonly CloseController close;
        private readonly Update update;
        private readonly ControllerAttached attached;
        private readonly ControllerButton button;
        private readonly ControllerAxis axis;
        private nint controller;
        private bool initialized;

        internal MenuPad(nint module)
        {
            this.module = module;
            initialize = Resolve<Initialize>("SDL_InitSubSystem");
            quit = Resolve<Quit>("SDL_QuitSubSystem");
            countJoysticks = Resolve<CountJoysticks>("SDL_NumJoysticks");
            isGameController = Resolve<ControllerIndex>("SDL_IsGameController");
            controllerType = Resolve<ControllerIndex>("SDL_GameControllerTypeForIndex");
            deviceGuid = Resolve<DeviceGuid>("SDL_JoystickGetDeviceGUID");
            hintBoolean = Resolve<HintBoolean>("SDL_GetHintBoolean");
            open = Resolve<OpenController>("SDL_GameControllerOpen");
            close = Resolve<CloseController>("SDL_GameControllerClose");
            update = Resolve<Update>("SDL_GameControllerUpdate");
            attached = Resolve<ControllerAttached>("SDL_GameControllerGetAttached");
            button = Resolve<ControllerButton>("SDL_GameControllerGetButton");
            axis = Resolve<ControllerAxis>("SDL_GameControllerGetAxis");
        }

        internal bool Initialize() => initialized = initialize(GameControllerSubsystem) == 0;

        /// <summary>Opens a pad when none is attached; reports whether SDL orders its face buttons by label.</summary>
        internal bool TryOpen(out bool nintendoLabels)
        {
            nintendoLabels = false;
            CloseController();
            if (!initialized && !Initialize())
                return false;
            update();
            var count = Math.Min(countJoysticks(), RetroArchPortCount);
            for (var index = 0; index < count; index++)
            {
                if (isGameController(index) == 0 || deviceGuid(index).Byte14 == XInputMarker)
                    continue;
                controller = open(index);
                if (controller == 0)
                    continue;
                nintendoLabels = controllerType(index) is SwitchPro or SwitchJoyConPair
                    && hintBoolean(FaceButtonLabels, 1) != 0;
                return true;
            }

            // Restart the subsystem so the next scan enumerates pads that reconnected since.
            quit(GameControllerSubsystem);
            Initialize();
            return false;
        }

        internal bool TryRead(out SdlPadState state)
        {
            state = default;
            if (controller == 0)
                return false;
            update();
            if (attached(controller) == 0)
            {
                CloseController();
                return false;
            }
            var buttons = 0;
            for (var index = 0; index < ButtonCount; index++)
                if (button(controller, index) != 0)
                    buttons |= 1 << index;
            state = new SdlPadState(buttons, axis(controller, 0), axis(controller, 1));
            return true;
        }

        private void CloseController()
        {
            if (controller != 0)
                close(controller);
            controller = 0;
        }

        public void Dispose()
        {
            CloseController();
            if (initialized)
                quit(GameControllerSubsystem);
            initialized = false;
            NativeLibrary.Free(module);
        }

        private T Resolve<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoystickGuid
    {
        public ulong Low, High;
        public readonly byte Byte14 => (byte)(High >> 48);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate JoystickGuid DeviceGuid(int index);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate short ControllerAxis(nint controller, int axis);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint OpenController(int index);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CloseController(nint controller);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Update();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ControllerAttached(nint controller);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte ControllerButton(nint controller, int button);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Initialize(uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Quit(uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CountJoysticks();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ControllerIndex(int index);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int HintBoolean([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int defaultValue);
}
