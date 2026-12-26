using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using Basis.Scripts.Settings;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Whether error reports leave the device. Ask holds each report until the exception prompt
    /// is answered. Send and Don't Send cover only the report the prompt showed; Always Send ships every held report and stops asking.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class BasisErrorReportConsent
    {
        public const string Ask = "ask";
        public const string Always = "always";
        public const string Never = "never";

        private const string TitleKey = "settings.developer.errorReports.title";
        private const string GeneralTab = "settings.tab.general";
        private const int MaxHeld = 50;

        static BasisErrorReportConsent()
        {
            BasisSettingsBindingPostLoad.Register(typeof(BasisErrorReportConsent));
        }

        public static BasisSettingsBinding<string> Mode = new("errorreportconsent", new BasisPlatformDefault<string>(Ask));

        public static bool IsAlways => Mode.RawValue == Always;
        public static bool IsAsk => Mode.RawValue != Always && Mode.RawValue != Never;

        private struct Held
        {
            public int Id;
            public byte Severity;
            public string System;
            public string Message;
            public string Stack;
        }

        [NoAutoStaticsCleanup] private static readonly object HeldLock = new object();
        private static readonly List<Held> _held = new List<Held>();
        private static int _nextId;

        [RuntimeInitializeOnLoadMethod]
        private static void Register()
        {
            _ = Mode;
            lock (HeldLock)
            {
                _held.Clear();
            }
            SettingsProvider.GeneralSectionBuilders.Remove((TitleKey, BuildSection));
            SettingsProvider.GeneralSectionBuilders.Add((TitleKey, BuildSection));
            SettingsProvider.AddPageResetAction(GeneralTab, Mode.ResetToDefault);
        }

        /// <summary>Whether the report still waits for an answer.</summary>
        public static bool IsHeld(int id)
        {
            lock (HeldLock)
            {
                return _held.Exists(report => report.Id == id);
            }
        }

        /// <summary>Holds a report for the prompt and returns its id, or 0 when the hold is full.</summary>
        public static int Hold(byte severity, string system, string message, string stackTrace)
        {
            lock (HeldLock)
            {
                if (_held.Count >= MaxHeld)
                {
                    return 0;
                }
                int id = ++_nextId;
                _held.Add(new Held { Id = id, Severity = severity, System = system, Message = message, Stack = stackTrace });
                return id;
            }
        }

        public static void Answer(int id, bool send, bool always)
        {
            if (always)
            {
                Mode.SetValue(Always);
            }
            List<Held> held;
            lock (HeldLock)
            {
                held = always ? new List<Held>(_held) : _held.FindAll(report => report.Id == id);
                _held.RemoveAll(report => always || report.Id == id);
            }
            if (!send)
            {
                return;
            }
            for (int index = 0; index < held.Count; index++)
            {
                BasisErrorReportSender.Report(held[index].Severity, held[index].System, held[index].Message, held[index].Stack);
            }
            if (always)
            {
                BasisCrashReportStore.TryReplay();
            }
        }

        public static void BuildSection(RectTransform container)
        {
            PanelDropdown mode = PanelDropdown.CreateNewEntry(container);
            mode.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.errorReports"));
            mode.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.errorReports.tooltip"));
            mode.AssignEntries(
                new List<string> { Ask, Always, Never },
                new List<string>
                {
                    BasisLocalization.Get("settings.developer.errorReports.ask"),
                    BasisLocalization.Get("settings.developer.errorReports.always"),
                    BasisLocalization.Get("settings.developer.errorReports.never"),
                });
            mode.AssignBinding(Mode);
        }
    }
}
