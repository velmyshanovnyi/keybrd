using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Keybrd.Core;

namespace Keybrd.Sapi
{
    // ---- Мінімальні оголошення інтерфейсів SAPI 5 (sapiddk.h) ----

    [ComImport, Guid("BE7A9CC9-5F9E-11D2-960F-00C04F8EE628"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpEventSink
    {
        void AddEvents(IntPtr pEventArray, uint ulCount);
        void GetEventInterest(out ulong pullEventInterest);
    }

    [ComImport, Guid("9880499B-CCE9-11D2-B503-00C04F797396"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpTTSEngineSite
    {
        void AddEvents(IntPtr pEventArray, uint ulCount);
        void GetEventInterest(out ulong pullEventInterest);
        [PreserveSig] uint GetActions();
        void Write(IntPtr pBuff, uint cb, out uint pcbWritten);
        void GetRate(out int pRateAdjust);
        void GetVolume(out ushort pusVolume);
        void GetSkipInfo(out int peType, out int plNumItems);
        void CompleteSkip(int ulNumSkipped);
    }

    [ComImport, Guid("A74D7C8E-4CC5-4F2F-A6EB-804DEE18500E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpTTSEngine
    {
        void Speak(uint dwSpeakFlags, ref Guid rguidFormatId, IntPtr pWaveFormatEx, IntPtr pTextFragList, IntPtr pOutputSite);
        void GetOutputFormat(IntPtr pTargetFmtId, IntPtr pTargetWaveFormatEx, out Guid pOutputFormatId, out IntPtr ppCoMemOutputWaveFormatEx);
    }

    [ComImport, Guid("14056581-E16C-11D2-BB90-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpDataKey
    {
        void SetData(IntPtr pszValueName, uint cbData, IntPtr pData);
        void GetData(IntPtr pszValueName, ref uint pcbData, IntPtr pData);
        void SetStringValue(IntPtr pszValueName, IntPtr pszValue);
        void GetStringValue([MarshalAs(UnmanagedType.LPWStr)] string pszValueName, out IntPtr ppszValue);
        void SetDWORD(IntPtr pszValueName, uint dwValue);
        void GetDWORD(IntPtr pszValueName, out uint pdwValue);
        void OpenKey(IntPtr pszSubKeyName, out IntPtr ppSubKey);
        void CreateKey(IntPtr pszSubKey, out IntPtr ppSubKey);
        void DeleteKey(IntPtr pszSubKey);
        void DeleteValue(IntPtr pszValueName);
        void EnumKeys(uint Index, out IntPtr ppszSubKeyName);
        void EnumValues(uint Index, out IntPtr ppszValueName);
    }

    [ComImport, Guid("14056589-E16C-11D2-BB90-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpObjectToken : ISpDataKey
    {
        void SetId(IntPtr pszCategoryId, IntPtr pszTokenId, bool fCreateIfNotExist);
        void GetId(out IntPtr ppszCoMemTokenId);
        void GetCategory(out IntPtr ppTokenCategory);
        void CreateInstance(IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppvObject);
        void GetStorageFileName(ref Guid clsidCaller, IntPtr pszValueName, IntPtr pszFileNameSpecifier, uint nFolder, out IntPtr ppszFilePath);
        void RemoveStorageFileName(ref Guid clsidCaller, IntPtr pszKeyName, bool fDeleteFile);
        void Remove(ref Guid pclsidCaller);
        void IsUISupported(IntPtr pszTypeOfUI, IntPtr pvExtraData, uint cbExtraData, IntPtr punkObject, out bool pfSupported);
        void DisplayUI(IntPtr hwndParent, IntPtr pszTitle, IntPtr pszTypeOfUI, IntPtr pvExtraData, uint cbExtraData, IntPtr punkObject);
        void MatchesAttributes(IntPtr pszAttributes, out bool pfMatches);
    }

    [ComImport, Guid("5B559F40-E952-11D2-BB91-00C04F8EE6C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpObjectWithToken
    {
        void SetObjectToken(ISpObjectToken pToken);
        void GetObjectToken(out ISpObjectToken ppToken);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SpvState
    {
        public int eAction; public ushort LangID; public ushort wReserved;
        public int EmphAdj; public int RateAdj; public uint Volume;
        public int PitchMiddle; public int PitchRange; public uint SilenceMSecs;
        public IntPtr pPhoneIds; public int ePartOfSpeech;
        public IntPtr pCategory, pBefore, pAfter;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SpvTextFrag
    {
        public IntPtr pNext; public SpvState State; public IntPtr pTextStart; public uint ulTextLen; public uint ulTextSrcOffset;
    }

    /// <summary>
    /// Рушій SAPI 5: бере текст від програми, просить Keybrd.Voice.exe його озвучити й віддає звук у систему.
    /// Параметри голосу (модель, диктор, шлях до помічника) лежать у ключі голосу в реєстрі.
    /// </summary>
    [ComVisible(true), Guid(Engine.ClsidText), ClassInterface(ClassInterfaceType.None), ProgId("Keybrd.SapiVoice")]
    public sealed class Engine : ISpTTSEngine, ISpObjectWithToken
    {
        public const string ClsidText = "B3C6F4A2-5E1D-4C8A-9F27-6D0A1E5B7C31";
        private static readonly Guid WaveFormatPcm = new Guid("C31ADBAE-527F-4FF5-A230-F62BB61FF70C");   // SPDFID_WaveFormatEx

        private string helperExe, model, tokens, mode;
        private int sid, rate = 22050;
        private double speed = 1.0;
        private Process helper;
        private StreamWriter helperIn;
        private string loaded;

        public void SetObjectToken(ISpObjectToken token)
        {
            Log("SetObjectToken"); tokenRef = token;
            helperExe = Str(token, "Helper"); model = Str(token, "Model"); tokens = Str(token, "Tokens"); mode = Str(token, "Mode");
            int.TryParse(Str(token, "Sid"), out sid);
            int.TryParse(Str(token, "Rate"), out rate); if (rate < 8000) rate = 22050;
            Log("token ok helper=" + helperExe + " rate=" + rate);
        }

        private ISpObjectToken tokenRef;
        public void GetObjectToken(out ISpObjectToken token) { token = tokenRef; }

        private static string Str(ISpObjectToken t, string name)
        {
            try
            {
                t.GetStringValue(name, out IntPtr p);
                if (p == IntPtr.Zero) return "";
                string s = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                return s ?? "";
            }
            catch { return ""; }
        }

        public void GetOutputFormat(IntPtr pTargetFmtId, IntPtr pTargetWaveFormatEx, out Guid pOutputFormatId, out IntPtr ppCoMemOutputWaveFormatEx)
        {
            Log("GetOutputFormat");
            pOutputFormatId = WaveFormatPcm;
            // WAVEFORMATEX: PCM, 1 канал, rate Гц, 16 біт.
            IntPtr p = Marshal.AllocCoTaskMem(18);
            Marshal.WriteInt16(p, 0, 1); Marshal.WriteInt16(p, 2, 1);
            Marshal.WriteInt32(p, 4, rate); Marshal.WriteInt32(p, 8, rate * 2);
            Marshal.WriteInt16(p, 12, 2); Marshal.WriteInt16(p, 14, 16); Marshal.WriteInt16(p, 16, 0);
            ppCoMemOutputWaveFormatEx = p;
            Log("GetOutputFormat done rate=" + rate);
        }

        public void Speak(uint dwSpeakFlags, ref Guid rguidFormatId, IntPtr pWaveFormatEx, IntPtr pTextFragList, IntPtr siteRaw)
        {
            Log("Speak enter");
            var site = (ISpTTSEngineSite)Marshal.GetObjectForIUnknown(siteRaw);
            var sb = new StringBuilder();
            for (IntPtr f = pTextFragList; f != IntPtr.Zero;)
            {
                var frag = (SpvTextFrag)Marshal.PtrToStructure(f, typeof(SpvTextFrag));
                if (frag.pTextStart != IntPtr.Zero && frag.ulTextLen > 0) sb.Append(Marshal.PtrToStringUni(frag.pTextStart, (int)frag.ulTextLen)).Append(' ');
                f = frag.pNext;
            }
            string text = sb.ToString().Trim(); Log("Speak text=[" + text + "] helper=" + helperExe + " model=" + model);
            if (text.Length == 0) return;

            // Швидкість із системи (−10…10) → швидкість моделі.
            try { site.GetRate(out int adj); speed = Math.Max(0.5, Math.Min(2.0, Math.Pow(1.1, adj / 2.0))); } catch { speed = 1.0; }

            try
            {
                foreach (string piece in Pieces(text))
                {
                    uint act = site.GetActions(); Log("actions " + act);
                    if (act <= 0xF && (act & 1) != 0) return;   // SPVES_ABORT
                    byte[] pcm = Synthesize(piece); Log("pcm=" + (pcm == null ? -1 : pcm.Length) + " actions=" + site.GetActions());
                    if (pcm == null) return;
                    Send(site, pcm);
                }
            }
            catch (Exception ex) { Log("Speak: " + ex); KillHelper(); }
        }

        /// <summary>Довгий текст ріжемо по реченнях, щоб звук починався швидко, а переривання діяло вчасно.</summary>
        private static IEnumerable<string> Pieces(string text)
        {
            var cur = new StringBuilder();
            foreach (char c in text)
            {
                cur.Append(c);
                if ((c == '.' || c == '!' || c == '?' || c == ';' || c == '\n') && cur.Length > 25) { yield return cur.ToString().Trim(); cur.Clear(); }
                else if (cur.Length > 220 && c == ' ') { yield return cur.ToString().Trim(); cur.Clear(); }
            }
            if (cur.ToString().Trim().Length > 0) yield return cur.ToString().Trim();
        }

        private void Send(ISpTTSEngineSite site, byte[] pcm)
        {
            const int Chunk = 8192;
            IntPtr buf = Marshal.AllocCoTaskMem(Chunk);
            try
            {
                for (int off = 0; off < pcm.Length; off += Chunk)
                {
                    uint a2 = site.GetActions(); if (a2 <= 0xF && (a2 & 1) != 0) return;
                    int n = Math.Min(Chunk, pcm.Length - off);
                    Marshal.Copy(pcm, off, buf, n);
                    site.Write(buf, (uint)n, out uint wr); if (off == 0) Log("first write " + n + " -> " + wr);
                }
            }
            finally { Marshal.FreeCoTaskMem(buf); }
        }

        private byte[] Synthesize(string text)
        {
            Log("Synthesize"); EnsureHelper(); Log("helper ready");
            string wav = Path.Combine(Path.GetTempPath(), "keybrd-sapi-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                var reply = Ask(new Dictionary<string, object> { ["cmd"] = "say", ["text"] = text, ["out"] = wav, ["speed"] = speed }, 60000);
                Log("say reply ok=" + Json.GetBool(reply, "ok", false) + " err=" + Json.GetString(reply, "error", "") + " exists=" + File.Exists(wav));
                if (!Json.GetBool(reply, "ok", false) || !File.Exists(wav)) return null;
                byte[] all = File.ReadAllBytes(wav);
                // Заголовок WAV 44 байти; помічник пише 16-бітний моно PCM того ж rate, що й у профілі голосу.
                if (all.Length <= 44) return null;
                var pcm = new byte[all.Length - 44];
                Buffer.BlockCopy(all, 44, pcm, 0, pcm.Length);
                return pcm;
            }
            finally { try { File.Delete(wav); } catch { } }
        }

        private void EnsureHelper()
        {
            string id = model + "|" + sid;
            if (helper != null && !helper.HasExited && loaded == id) return;
            if (helper == null || helper.HasExited)
            {
                var psi = new ProcessStartInfo(helperExe)
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(helperExe),
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                helper = Process.Start(psi);
                helperIn = new StreamWriter(helper.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
                helper.ErrorDataReceived += (s, e) => { };
                helper.BeginErrorReadLine();
                loaded = null;
            }
            var reply = Ask(new Dictionary<string, object> { ["cmd"] = "load", ["model"] = model, ["tokens"] = tokens, ["mode"] = mode, ["sid"] = sid, ["threads"] = 2 }, 90000);
            if (!Json.GetBool(reply, "ok", false)) throw new InvalidOperationException("model");
            loaded = id;
        }

        private IDictionary<string, object> Ask(Dictionary<string, object> request, int timeoutMs)
        {
            helperIn.WriteLine(Json.Write(request).Replace("\r", "").Replace("\n", ""));
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                var read = helper.StandardOutput.ReadLineAsync();
                if (!read.Wait(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds))) { KillHelper(); throw new TimeoutException(); }
                string line = read.Result;
                if (line == null) { KillHelper(); throw new InvalidOperationException(); }
                line = line.Trim();
                if (line.StartsWith("{")) return Json.Parse(line) as IDictionary<string, object>;
            }
        }

        private void KillHelper()
        {
            try { if (helper != null && !helper.HasExited) helper.Kill(); } catch { }
            helper = null; loaded = null;
        }

        internal static void Log(string s) { if (Environment.GetEnvironmentVariable("KEYBRD_SAPI_LOG") == null) return; try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "keybrd-sapi.log"), DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine); } catch { } }

        ~Engine() { KillHelper(); }
    }
}
