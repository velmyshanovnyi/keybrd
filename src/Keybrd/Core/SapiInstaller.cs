using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace Keybrd.Core
{
    /// <summary>
    /// Реєстрація наших нейромережевих голосів у Windows як голосів SAPI 5, щоб їх бачили й інші програми.
    /// Потрібні права адміністратора: тренажер сам запускає себе з параметром «--sapi» через запит UAC.
    /// Рушій — керована COM-бібліотека Keybrd.Sapi.dll (вбудована в exe); вона кличе Keybrd.Voice.exe.
    /// </summary>
    public static class SapiInstaller
    {
        private const string Clsid = "{B3C6F4A2-5E1D-4C8A-9F27-6D0A1E5B7C31}";
        private const string TokensPath = @"SOFTWARE\Microsoft\Speech\Voices\Tokens";

        public static string TokenName(string voiceId, int sid) => "Keybrd-" + voiceId + "-" + sid;

        public static string DllPath => Path.Combine(VoiceStore.ChosenRoot, "sapi", "Keybrd.Sapi.dll");

        /// <summary>Чи зареєстрований цей голос у Windows (видно і 64-бітним програмам).</summary>
        public static bool IsRegistered(string voiceId, int sid)
        {
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hk.OpenSubKey(TokensPath + "\\" + TokenName(voiceId, sid))) return k != null;
            }
            catch { return false; }
        }

        public static bool IsAdmin()
        {
            using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }

        /// <summary>Запустити встановлення/видалення голосу з правами адміністратора й дочекатись результату. Повертає текст помилки або null.</summary>
        public static string RunElevated(string action, string voiceId, int sid, int rate)
        {
            try
            {
                var psi = new ProcessStartInfo(Assembly.GetEntryAssembly().Location, $"--sapi {action} {voiceId} {sid} {rate}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(120000);
                    return p.ExitCode == 0 ? null : "не вдалося виконати зміну в системі (код " + p.ExitCode + ")";
                }
            }
            catch (System.ComponentModel.Win32Exception) { return "запит адміністратора скасовано"; }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Точка входу в режимі «--sapi action id sid rate» (уже з правами адміністратора). Код виходу 0 — успіх.</summary>
        public static int Run(string[] args)
        {
            try
            {
                AppConfig.Load();
                string action = args[2], id = args[3];
                int sid = int.Parse(args[4]), rate = int.Parse(args[5]);
                var v = VoiceStore.Find(id);
                if (v == null) return 2;
                if (action == "install") { Install(v, sid, rate); return 0; }
                if (action == "remove") { Remove(v, sid); return 0; }
                return 3;
            }
            catch { return 1; }
        }

        private static void Install(NeuralVoiceInfo v, int sid, int rate)
        {
            string dll = DllPath;
            Directory.CreateDirectory(Path.GetDirectoryName(dll));
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Keybrd.Sapi.dll"))
            using (var f = File.Create(dll)) s.CopyTo(f);

            Regasm(true, dll);
            var sp = v.Speaker(sid);
            string dir = VoiceStore.ModelDir(v.Id);
            string helper = Path.Combine(VoiceStore.RuntimeDir, "Keybrd.Voice.exe");
            string lang = v.Lang == "en" ? "409" : "422";
            string display = "Keybrd " + (sp != null ? sp.Name : v.Title);
            string gender = sp != null && sp.Gender == "m" ? "Male" : sp != null && sp.Gender == "n" ? "Neutral" : "Female";

            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var k = hk.CreateSubKey(TokensPath + "\\" + TokenName(v.Id, sid)))
                {
                    k.SetValue("", display);
                    k.SetValue(lang, display);
                    k.SetValue("CLSID", Clsid);
                    k.SetValue("Helper", helper); k.SetValue("Model", Path.Combine(dir, v.Model)); k.SetValue("Tokens", Path.Combine(dir, v.Tokens));
                    k.SetValue("Mode", v.Mode ?? "text"); k.SetValue("Sid", sid.ToString()); k.SetValue("Rate", rate.ToString());
                    using (var a = k.CreateSubKey("Attributes"))
                    {
                        a.SetValue("Name", display); a.SetValue("Vendor", "Keybrd"); a.SetValue("Language", lang);
                        a.SetValue("Gender", gender); a.SetValue("Age", "Adult");
                    }
                }
        }

        private static void Remove(NeuralVoiceInfo v, int sid)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    try { hk.DeleteSubKeyTree(TokensPath + "\\" + TokenName(v.Id, sid), false); } catch { }
            // Якщо наших голосів у системі більше немає, знімаємо й саму COM-реєстрацію.
            using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = hk.OpenSubKey(TokensPath))
                if (k != null && k.GetSubKeyNames().Any(n => n.StartsWith("Keybrd-"))) return;
            if (File.Exists(DllPath)) Regasm(false, DllPath);
        }

        private static void Regasm(bool register, string dll)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var fw in new[] { "Framework64", "Framework" })
            {
                string exe = Path.Combine(win, "Microsoft.NET", fw, "v4.0.30319", "regasm.exe");
                if (!File.Exists(exe)) continue;
                var psi = new ProcessStartInfo(exe, (register ? "/codebase /nologo /silent " : "/unregister /nologo /silent ") + "\"" + dll + "\"") { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { p.WaitForExit(60000); if (register && p.ExitCode != 0) throw new InvalidOperationException("regasm"); }
            }
        }
    }
}
