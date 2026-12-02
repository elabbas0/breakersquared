using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Every key the game reads, by what it does rather than which key it is. Each control is an Input System
    /// action with a default key; the player can give it another in Settings ▸ Controls, and that choice is kept.
    /// Code asks <c>Controls.Lights.Pressed</c> or <c>Controls.Throttle.Down</c>, never for a key by name, and the
    /// interface shows <see cref="Control.Key"/>, so what is on screen is what the player has set.
    /// <para>Gamepad sticks and triggers are read where they are used (they are not buttons to be moved about).
    /// Menu keys (arrows, Enter, Escape) and developer keys are fixed.</para>
    /// </summary>
    public static class Controls
    {
        public sealed class Control
        {
            public string Id, Label, Group;
            public InputAction Action;
            /// <summary>Held down.</summary>
            public bool Down => Action.IsPressed();
            /// <summary>Went down this frame.</summary>
            public bool Pressed => Action.WasPressedThisFrame();
            /// <summary>The key as the interface shows it: "W", "SPACE", "LEFT SHIFT".</summary>
            public string Key
            {
                get
                {
                    if (Rebinding == this) return "PRESS A KEY";
                    string s = Action.bindings.Count > 0 ? Action.GetBindingDisplayString(0, InputBinding.DisplayStringOptions.DontIncludeInteractions) : "";
                    return string.IsNullOrEmpty(s) ? "—" : s.ToUpperInvariant();
                }
            }
        }

        public const string Driving = "DRIVING", Cab = "LIGHTS AND CAB", OnFoot = "ON FOOT AND WORK";
        public static readonly string[] Groups = { Driving, Cab, OnFoot };
        public static readonly List<Control> All = new List<Control>(48);
        /// <summary>The control waiting for the player to press its new key, or null.</summary>
        public static Control Rebinding { get; private set; }

        private static readonly InputActionMap Map = new InputActionMap("breaker");
        private static InputActionRebindingExtensions.RebindingOperation _operation;
        private const string Saved = "controls.keys";

        private static Control Add(string group, string id, string label, string key, string also = null)
        {
            InputAction action = Map.AddAction(id, InputActionType.Button, "<Keyboard>/" + key);
            if (also != null) action.AddBinding("<Keyboard>/" + also);
            var c = new Control { Id = id, Label = label, Group = group, Action = action };
            All.Add(c);
            return c;
        }

        // ---- driving
        public static readonly Control Throttle = Add(Driving, "throttle", "ACCELERATE", "w", "upArrow");
        public static readonly Control Brake = Add(Driving, "brake", "BRAKE", "s", "downArrow");
        public static readonly Control SteerLeft = Add(Driving, "steer_left", "STEER LEFT", "a", "leftArrow");
        public static readonly Control SteerRight = Add(Driving, "steer_right", "STEER RIGHT", "d", "rightArrow");
        public static readonly Control Clutch = Add(Driving, "clutch", "CLUTCH", "leftShift");
        public static readonly Control ShiftUp = Add(Driving, "shift_up", "GEAR UP", "e");
        public static readonly Control ShiftDown = Add(Driving, "shift_down", "GEAR DOWN", "q");
        public static readonly Control Mode = Add(Driving, "mode", "GEARBOX MODE", "c");
        public static readonly Control ParkBrake = Add(Driving, "park_brake", "PARKING BRAKE", "space");
        public static readonly Control RangeHigh = Add(Driving, "range_high", "HIGH RANGE", "1");
        public static readonly Control RangeLow = Add(Driving, "range_low", "LOW RANGE", "3");
        public static readonly Control DiffLock = Add(Driving, "diff_lock", "DIFF LOCK", "l");

        // ---- lights and cab
        public static readonly Control Ignition = Add(Cab, "ignition", "IGNITION", "i");
        public static readonly Control Starter = Add(Cab, "starter", "STARTER", "t");
        public static readonly Control Lights = Add(Cab, "lights", "LIGHTS", "k");
        public static readonly Control HighBeam = Add(Cab, "high_beam", "MAIN BEAM", "j");
        public static readonly Control Fog = Add(Cab, "fog", "FOG LAMPS", "n");
        public static readonly Control DriveLamps = Add(Cab, "drive_lamps", "DRIVING LAMPS", "m");
        public static readonly Control Search = Add(Cab, "search", "SEARCH LAMP", "semicolon");
        public static readonly Control Dome = Add(Cab, "dome", "CAB LIGHT", "o");
        public static readonly Control Hazard = Add(Cab, "hazard", "HAZARD LIGHTS", "b");
        public static readonly Control TurnLeft = Add(Cab, "turn_left", "INDICATE LEFT", "z");
        public static readonly Control TurnRight = Add(Cab, "turn_right", "INDICATE RIGHT", "x");
        public static readonly Control Wipers = Add(Cab, "wipers", "WIPERS", "v");
        public static readonly Control LessAir = Add(Cab, "less_air", "TYRES: LESS AIR", "g", "comma");
        public static readonly Control MoreAir = Add(Cab, "more_air", "TYRES: MORE AIR", "h", "period");

        // ---- on foot and work
        public static readonly Control Forward = Add(OnFoot, "forward", "WALK FORWARD", "w");
        public static readonly Control Back = Add(OnFoot, "back", "WALK BACK", "s");
        public static readonly Control Left = Add(OnFoot, "left", "STEP LEFT", "a");
        public static readonly Control Right = Add(OnFoot, "right", "STEP RIGHT", "d");
        public static readonly Control Run = Add(OnFoot, "run", "RUN", "leftShift");
        public static readonly Control Jump = Add(OnFoot, "jump", "JUMP", "space");
        public static readonly Control Use = Add(OnFoot, "use", "GET IN / GET OUT", "f");
        public static readonly Control Read = Add(OnFoot, "read", "READ / PICK UP", "e");
        public static readonly Control Point = Add(OnFoot, "point", "POINTER (HOLD)", "leftAlt");
        public static readonly Control Load1 = Add(OnFoot, "load_1", "TAKE LOAD 1", "4");
        public static readonly Control Load2 = Add(OnFoot, "load_2", "TAKE LOAD 2", "5");
        public static readonly Control Load3 = Add(OnFoot, "load_3", "TAKE LOAD 3", "6");
        public static readonly Control WinchHook = Add(OnFoot, "winch_hook", "WINCH: HOOK / LET GO", "r");
        public static readonly Control WinchIn = Add(OnFoot, "winch_in", "WINCH: WIND IN", "u");
        public static readonly Control WinchOut = Add(OnFoot, "winch_out", "WINCH: PAY OUT", "y");
        public static readonly Control Fob = Add(OnFoot, "fob", "FIND MY VEHICLE", "0");
        public static readonly Control PhoneKey = Add(OnFoot, "phone", "PHONE: TAKE OUT / ANSWER", "p");
        public static readonly Control PhoneUp = Add(OnFoot, "phone_up", "PHONE: UP", "pageUp");
        public static readonly Control PhoneDown = Add(OnFoot, "phone_down", "PHONE: DOWN", "pageDown");
        public static readonly Control PhoneOk = Add(OnFoot, "phone_ok", "PHONE: OPEN", "enter");
        public static readonly Control PhoneBack = Add(OnFoot, "phone_back", "PHONE: BACK", "delete");
        public static readonly Control Stake = Add(OnFoot, "stake", "PLACE A ROUTE STAKE", "7");
        public static readonly Control Walkie = Add(OnFoot, "walkie", "WALKIE-TALKIE (HOLD)", "leftCtrl");
        public static readonly Control Drink = Add(OnFoot, "drink", "DRINK FROM THE FLASK", "8");
        public static readonly Control Eat = Add(OnFoot, "eat", "EAT A SANDWICH", "9");

        static Controls()
        {
            string saved = PlayerPrefs.GetString(Saved, "");
            if (saved.Length > 0)
            {
                try { Map.LoadBindingOverridesFromJson(saved); }
                catch (Exception) { PlayerPrefs.DeleteKey(Saved); }
            }
            Map.Enable();
        }

        /// <summary>The controls of one group, in the order they are listed.</summary>
        public static List<Control> In(string group)
        {
            var list = new List<Control>();
            foreach (Control c in All) if (c.Group == group) list.Add(c);
            return list;
        }

        /// <summary>Wait for the player to press the new key for a control (Escape leaves it as it was). <paramref name="done"/> is called either way.</summary>
        public static void Rebind(Control control, Action done)
        {
            if (Rebinding != null || control == null) return;
            Rebinding = control;
            control.Action.Disable();
            _operation = control.Action.PerformInteractiveRebinding(0)
                .WithControlsExcluding("<Mouse>")
                .WithControlsExcluding("<Pointer>")
                .WithControlsExcluding("<Gamepad>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(_ => Finish(control, true, done))
                .OnCancel(_ => Finish(control, false, done));
            _operation.Start();
        }

        private static void Finish(Control control, bool changed, Action done)
        {
            _operation?.Dispose();
            _operation = null;
            control.Action.Enable();
            Rebinding = null;
            if (changed)
            {
                PlayerPrefs.SetString(Saved, Map.SaveBindingOverridesAsJson());
                PlayerPrefs.Save();
            }
            done?.Invoke();
        }

        /// <summary>Every control back to the key it shipped with.</summary>
        public static void Reset()
        {
            Map.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(Saved);
            PlayerPrefs.Save();
        }
    }
}
