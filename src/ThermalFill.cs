// ThermalFill - overlay automation for Thermal Cam 2.5.1
// Talks to the UI Automation libraries through reflection, so the binary itself
// carries no Windows-only assembly references and runs on any .NET Framework 4.x.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ThermalFill")]
[assembly: AssemblyDescription("Overlay automation for Thermal Cam")]
[assembly: AssemblyProduct("ThermalFill")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace ThermalFill
{
    // ================================================================= UIA via reflection
    public static class Ua
    {
        public const int ScopeElement = 1, ScopeChildren = 2, ScopeDescendants = 4;

        static bool loaded, failed;
        static string loadError = "";
        static Assembly aClient, aTypes;
        static Type tElement, tWalker, tCondition, tPropCond, tAndCond, tCtrlType, tScope, tProp, tColl;
        static MethodInfo mFindAll, mFindFirst, mGetProp, mSetFocus, mTryPattern, mFirstChild, mNextSibling;
        static PropertyInfo pRoot, pCollCount, pCollItem, pCtrlWalker;
        static object walker;
        static Dictionary<string, object> props = new Dictionary<string, object>();
        static Dictionary<string, object> ctrlTypes = new Dictionary<string, object>();
        static Dictionary<string, object> patterns = new Dictionary<string, object>();
        static Dictionary<string, Type> patternTypes = new Dictionary<string, Type>();

        public static string Error { get { return loadError; } }

        public static bool Load()
        {
            if (loaded) return true;
            if (failed) return false;
            try
            {
                aClient = LoadOne("UIAutomationClient");
                aTypes = LoadOne("UIAutomationTypes");
                if (aClient == null) throw new Exception("UIAutomationClient.dll не завантажилась");
                if (aTypes == null) aTypes = aClient;

                tElement = Find("System.Windows.Automation.AutomationElement");
                tWalker = Find("System.Windows.Automation.TreeWalker");
                tCondition = Find("System.Windows.Automation.Condition");
                tPropCond = Find("System.Windows.Automation.PropertyCondition");
                tAndCond = Find("System.Windows.Automation.AndCondition");
                tCtrlType = Find("System.Windows.Automation.ControlType");
                tScope = Find("System.Windows.Automation.TreeScope");
                tProp = Find("System.Windows.Automation.AutomationProperty");
                tColl = Find("System.Windows.Automation.AutomationElementCollection");

                pRoot = tElement.GetProperty("RootElement", BindingFlags.Public | BindingFlags.Static);
                mFindAll = tElement.GetMethod("FindAll", new Type[] { tScope, tCondition });
                mFindFirst = tElement.GetMethod("FindFirst", new Type[] { tScope, tCondition });
                mGetProp = tElement.GetMethod("GetCurrentPropertyValue", new Type[] { tProp });
                mSetFocus = tElement.GetMethod("SetFocus", new Type[0]);
                mTryPattern = tElement.GetMethod("TryGetCurrentPattern");
                pCollCount = tColl.GetProperty("Count");
                pCollItem = tColl.GetProperty("Item");
                pCtrlWalker = tWalker.GetProperty("ControlViewWalker", BindingFlags.Public | BindingFlags.Static);
                walker = pCtrlWalker.GetValue(null, null);
                mFirstChild = tWalker.GetMethod("GetFirstChild", new Type[] { tElement });
                mNextSibling = tWalker.GetMethod("GetNextSibling", new Type[] { tElement });

                string[] pn = new string[] { "Name", "ClassName", "AutomationId", "ControlType",
                    "ProcessId", "NativeWindowHandle", "IsEnabled", "BoundingRectangle", "IsOffscreen" };
                for (int i = 0; i < pn.Length; i++)
                {
                    FieldInfo f = tElement.GetField(pn[i] + "Property", BindingFlags.Public | BindingFlags.Static);
                    if (f != null) props[pn[i]] = f.GetValue(null);
                }
                string[] cn = new string[] { "Button", "Window", "Text", "Tab", "TabItem", "ListItem",
                    "Edit", "ComboBox", "CheckBox", "RadioButton", "Pane", "Group", "List", "Menu", "MenuItem", "ProgressBar" };
                for (int i = 0; i < cn.Length; i++)
                {
                    FieldInfo f = tCtrlType.GetField(cn[i], BindingFlags.Public | BindingFlags.Static);
                    if (f != null) ctrlTypes[cn[i]] = f.GetValue(null);
                }
                string[] px = new string[] { "Value", "RangeValue", "Toggle", "SelectionItem", "Invoke", "ExpandCollapse", "Text", "Selection" };
                for (int i = 0; i < px.Length; i++)
                {
                    Type t = Find("System.Windows.Automation." + px[i] + "Pattern");
                    if (t == null) continue;
                    patternTypes[px[i]] = t;
                    FieldInfo f = t.GetField("Pattern", BindingFlags.Public | BindingFlags.Static);
                    if (f != null) patterns[px[i]] = f.GetValue(null);
                }
                loaded = true;
                return true;
            }
            catch (Exception ex)
            {
                failed = true;
                loadError = ex.Message;
                return false;
            }
        }

        static Assembly LoadOne(string name)
        {
            string[] full = new string[] {
                name + ", Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35",
                name };
            for (int i = 0; i < full.Length; i++)
            {
                try { Assembly a = Assembly.Load(full[i]); if (a != null) return a; }
                catch { }
            }
            try
            {
                string rt = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
                string[] cand = new string[] {
                    Path.Combine(Path.Combine(rt, "WPF"), name + ".dll"),
                    Path.Combine(rt, name + ".dll") };
                for (int i = 0; i < cand.Length; i++)
                    if (File.Exists(cand[i])) return Assembly.LoadFrom(cand[i]);
            }
            catch { }
            return null;
        }

        static Type Find(string full)
        {
            Type t = null;
            if (aClient != null) t = aClient.GetType(full, false);
            if (t == null && aTypes != null) t = aTypes.GetType(full, false);
            if (t == null) t = Type.GetType(full, false);
            return t;
        }

        // ---- elements -------------------------------------------------
        public static object Root()
        {
            try { return pRoot.GetValue(null, null); } catch { return null; }
        }

        static object Scope(int v) { return Enum.ToObject(tScope, v); }

        public static object CondTrue()
        {
            try
            {
                FieldInfo f = tCondition.GetField("TrueCondition", BindingFlags.Public | BindingFlags.Static);
                return f == null ? null : f.GetValue(null);
            }
            catch { return null; }
        }

        public static object CondProp(string prop, object val)
        {
            try
            {
                if (!props.ContainsKey(prop)) return null;
                return Activator.CreateInstance(tPropCond, new object[] { props[prop], val });
            }
            catch { return null; }
        }

        public static object CondCtrl(string ctrlType)
        {
            if (!ctrlTypes.ContainsKey(ctrlType)) return null;
            return CondProp("ControlType", ctrlTypes[ctrlType]);
        }

        public static object CondAnd(object a, object b)
        {
            try
            {
                Array arr = Array.CreateInstance(tCondition, 2);
                arr.SetValue(a, 0); arr.SetValue(b, 1);
                return Activator.CreateInstance(tAndCond, new object[] { arr });
            }
            catch { return null; }
        }

        public static List<object> FindAll(object el, int scope, object cond)
        {
            List<object> res = new List<object>();
            if (el == null) return res;
            if (cond == null) cond = CondTrue();
            try
            {
                object coll = mFindAll.Invoke(el, new object[] { Scope(scope), cond });
                if (coll == null) return res;
                int n = (int)pCollCount.GetValue(coll, null);
                for (int i = 0; i < n; i++)
                {
                    object o = null;
                    try { o = pCollItem.GetValue(coll, new object[] { i }); } catch { }
                    if (o != null) res.Add(o);
                }
            }
            catch { }
            return res;
        }

        public static object FindFirst(object el, int scope, object cond)
        {
            if (el == null || cond == null) return null;
            try { return mFindFirst.Invoke(el, new object[] { Scope(scope), cond }); }
            catch { return null; }
        }

        public static object Prop(object el, string name)
        {
            if (el == null || !props.ContainsKey(name)) return null;
            try { return mGetProp.Invoke(el, new object[] { props[name] }); }
            catch { return null; }
        }

        public static string Str(object el, string name)
        {
            object o = Prop(el, name);
            return o == null ? "" : o.ToString();
        }

        public static int Int(object el, string name)
        {
            object o = Prop(el, name);
            if (o == null) return 0;
            try { return Convert.ToInt32(o); } catch { return 0; }
        }

        public static bool Bool(object el, string name)
        {
            object o = Prop(el, name);
            if (o == null) return false;
            try { return Convert.ToBoolean(o); } catch { return false; }
        }

        public static double[] Rect(object el)
        {
            object o = Prop(el, "BoundingRectangle");
            if (o == null) return null;
            try
            {
                Type t = o.GetType();
                double x = Convert.ToDouble(t.GetProperty("X").GetValue(o, null));
                double y = Convert.ToDouble(t.GetProperty("Y").GetValue(o, null));
                double w = Convert.ToDouble(t.GetProperty("Width").GetValue(o, null));
                double h = Convert.ToDouble(t.GetProperty("Height").GetValue(o, null));
                return new double[] { x, y, w, h };
            }
            catch { return null; }
        }

        public static void SetFocus(object el)
        {
            try { mSetFocus.Invoke(el, null); } catch { }
        }

        public static object FirstChild(object el)
        {
            try { return mFirstChild.Invoke(walker, new object[] { el }); } catch { return null; }
        }

        public static object NextSibling(object el)
        {
            try { return mNextSibling.Invoke(walker, new object[] { el }); } catch { return null; }
        }

        // ---- patterns -------------------------------------------------
        public static object GetPattern(object el, string name)
        {
            if (el == null || !patterns.ContainsKey(name)) return null;
            try
            {
                object[] args = new object[] { patterns[name], null };
                bool ok = (bool)mTryPattern.Invoke(el, args);
                return ok ? args[1] : null;
            }
            catch { return null; }
        }

        public static bool Has(object el, string name) { return GetPattern(el, name) != null; }

        static object CurrentOf(object pat)
        {
            if (pat == null) return null;
            try { return pat.GetType().GetProperty("Current").GetValue(pat, null); }
            catch { return null; }
        }

        static object Member(object cur, string name)
        {
            if (cur == null) return null;
            try
            {
                PropertyInfo p = cur.GetType().GetProperty(name);
                if (p != null) return p.GetValue(cur, null);
                FieldInfo f = cur.GetType().GetField(name);
                if (f != null) return f.GetValue(cur);
            }
            catch { }
            return null;
        }

        public static string ValueGet(object el)
        {
            object o = Member(CurrentOf(GetPattern(el, "Value")), "Value");
            return o == null ? null : o.ToString();
        }

        public static bool ValueReadOnly(object el)
        {
            object o = Member(CurrentOf(GetPattern(el, "Value")), "IsReadOnly");
            if (o == null) return false;
            try { return Convert.ToBoolean(o); } catch { return false; }
        }

        public static string ValueSet(object el, string v)
        {
            object p = GetPattern(el, "Value");
            if (p == null) return "немає ValuePattern";
            try
            {
                p.GetType().GetMethod("SetValue", new Type[] { typeof(string) }).Invoke(p, new object[] { v });
                return "";
            }
            catch (Exception ex) { return Inner(ex); }
        }

        public static double[] RangeGet(object el)
        {
            object cur = CurrentOf(GetPattern(el, "RangeValue"));
            if (cur == null) return null;
            try
            {
                return new double[] {
                    Convert.ToDouble(Member(cur, "Value")),
                    Convert.ToDouble(Member(cur, "Minimum")),
                    Convert.ToDouble(Member(cur, "Maximum")) };
            }
            catch { return null; }
        }

        public static string RangeSet(object el, double v)
        {
            object p = GetPattern(el, "RangeValue");
            if (p == null) return "немає RangeValuePattern";
            try
            {
                p.GetType().GetMethod("SetValue", new Type[] { typeof(double) }).Invoke(p, new object[] { v });
                return "";
            }
            catch (Exception ex) { return Inner(ex); }
        }

        public static int ToggleState(object el)
        {
            object o = Member(CurrentOf(GetPattern(el, "Toggle")), "ToggleState");
            if (o == null) return -1;
            try { return Convert.ToInt32(o); } catch { return -1; }   // 0=Off 1=On 2=Indeterminate
        }

        public static string Toggle(object el)
        {
            object p = GetPattern(el, "Toggle");
            if (p == null) return "немає TogglePattern";
            try { p.GetType().GetMethod("Toggle", new Type[0]).Invoke(p, null); return ""; }
            catch (Exception ex) { return Inner(ex); }
        }

        public static bool IsSelected(object el)
        {
            object o = Member(CurrentOf(GetPattern(el, "SelectionItem")), "IsSelected");
            if (o == null) return false;
            try { return Convert.ToBoolean(o); } catch { return false; }
        }

        public static string SelectItem(object el)
        {
            object p = GetPattern(el, "SelectionItem");
            if (p == null) return "немає SelectionItemPattern";
            try { p.GetType().GetMethod("Select", new Type[0]).Invoke(p, null); return ""; }
            catch (Exception ex) { return Inner(ex); }
        }

        public static string InvokeIt(object el)
        {
            object p = GetPattern(el, "Invoke");
            if (p == null) return "немає InvokePattern";
            try { p.GetType().GetMethod("Invoke", new Type[0]).Invoke(p, null); return ""; }
            catch (Exception ex) { return Inner(ex); }
        }

        public static string Expand(object el, bool open)
        {
            object p = GetPattern(el, "ExpandCollapse");
            if (p == null) return "немає ExpandCollapsePattern";
            try
            {
                p.GetType().GetMethod(open ? "Expand" : "Collapse", new Type[0]).Invoke(p, null);
                return "";
            }
            catch (Exception ex) { return Inner(ex); }
        }

        public static string CtrlName(object el)
        {
            object o = Prop(el, "ControlType");
            if (o == null) return "";
            try
            {
                PropertyInfo p = o.GetType().GetProperty("ProgrammaticName");
                string s = p == null ? o.ToString() : (string)p.GetValue(o, null);
                int i = s.LastIndexOf('.');
                return i < 0 ? s : s.Substring(i + 1);
            }
            catch { return ""; }
        }

        static string Inner(Exception ex)
        {
            Exception e = ex;
            while (e.InnerException != null) e = e.InnerException;
            return e.Message;
        }
    }

    // ================================================================= INI
    public class Ini
    {
        Dictionary<string, List<string[]>> d = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
        List<string> order = new List<string>();

        public List<string> Sections { get { return order; } }

        public List<string[]> Section(string name)
        {
            if (!d.ContainsKey(name)) { d[name] = new List<string[]>(); order.Add(name); }
            return d[name];
        }
        public bool Has(string name) { return d.ContainsKey(name); }
        public void Remove(string name)
        {
            if (d.ContainsKey(name)) d.Remove(name);
            for (int i = order.Count - 1; i >= 0; i--)
                if (string.Equals(order[i], name, StringComparison.OrdinalIgnoreCase)) order.RemoveAt(i);
        }
        public string Get(string s, string k, string def)
        {
            if (!d.ContainsKey(s)) return def;
            List<string[]> l = d[s];
            for (int i = 0; i < l.Count; i++)
                if (string.Equals(l[i][0], k, StringComparison.OrdinalIgnoreCase)) return l[i][1];
            return def;
        }
        public int GetInt(string s, string k, int def)
        { int v; if (int.TryParse(Get(s, k, ""), out v)) return v; return def; }
        public bool GetBool(string s, string k, bool def)
        {
            string v = Get(s, k, "").Trim();
            if (v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return def;
        }
        public void Set(string s, string k, string v)
        {
            List<string[]> l = Section(s);
            for (int i = 0; i < l.Count; i++)
                if (string.Equals(l[i][0], k, StringComparison.OrdinalIgnoreCase)) { l[i][1] = v; return; }
            l.Add(new string[] { k, v });
        }
        public void Set(string s, string k, int v) { Set(s, k, v.ToString(CultureInfo.InvariantCulture)); }
        public void Set(string s, string k, bool v) { Set(s, k, v ? "1" : "0"); }
        public void Add(string s, string k, string v) { Section(s).Add(new string[] { k, v }); }

        public static Ini Load(string path)
        {
            Ini ini = new Ini();
            if (!File.Exists(path)) return ini;
            string cur = "Settings";
            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); } catch { return ini; }
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0 || t.StartsWith(";") || t.StartsWith("#")) continue;
                if (t.StartsWith("[") && t.EndsWith("]")) { cur = t.Substring(1, t.Length - 2).Trim(); ini.Section(cur); continue; }
                int eq = t.IndexOf('=');
                if (eq < 0) continue;
                ini.Add(cur, t.Substring(0, eq).Trim(), t.Substring(eq + 1).Trim());
            }
            return ini;
        }

        public void Save(string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("; ThermalFill - налаштування. Можна правити вручну, програма має бути закрита.\r\n\r\n");
            for (int i = 0; i < order.Count; i++)
            {
                sb.Append("[").Append(order[i]).Append("]\r\n");
                List<string[]> l = d[order[i]];
                for (int j = 0; j < l.Count; j++) sb.Append(l[j][0]).Append("=").Append(l[j][1]).Append("\r\n");
                sb.Append("\r\n");
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }

    // ================================================================= settings
    public class Cfg
    {
        // connection
        public string WinTitle = "Thermal Cam";
        public int StepDelay = 150;
        public int PageDelay = 500;
        public bool ClickFallback = true;
        public bool AllowWrite = false;
        public bool AutoAttach = true;

        // hotkeys
        public bool HkEnabled = true;
        public string HkApply = "F9";
        public string HkCal = "F10";
        public string HkStop = "F12";

        // calibration
        public string CalOrder = "lid,shutter,background";
        public bool CalLid = true, CalSaveLid = true, CalShutter = true, CalBg = true;
        public int CalLidTimeout = 120, CalShutterTimeout = 30, CalBgTimeout = 30;
        public int CalPause = 800;
        public bool CalApplyParamsFirst = false;

        // flash
        public string F1Type = "system_cfg.bin", F1Dev = "system_cfg.bin", F1Path = "";
        public string F2Type = "", F2Dev = "", F2Path = "";
        public string UsbFilter = "VID_3474&PID_43E1";
        public string BtnReload = "Reload", BtnConnect = "Connect";
        public int DelUsbOff = 1500, DelAfterReload = 2000, DelUsbOn = 4000, DelAfterConnect = 6000;
        public int FlashTimeout = 300;
        public bool AutoOk = true;
        public bool FlashThenCal = false;

        // result detection
        public string OkWords = "success;succeed;successfully;complete;ok!";
        public string FailWords = "fail;failed;error;timeout;invalid";

        // log
        public bool LogToFile = true;
        public bool LogCsv = true;
        public int LogKeep = 2000;
        public bool ShowLog = true;
        public bool DarkTheme = true;

        // updates
        public bool UpdCheck = true;
        public string UpdRepo = "owllx/ThermalFill";

        public string ActiveProfile = "default";

        public void Load(Ini i)
        {
            WinTitle = i.Get("Connection", "WinTitle", WinTitle);
            StepDelay = i.GetInt("Connection", "StepDelay", StepDelay);
            PageDelay = i.GetInt("Connection", "PageDelay", PageDelay);
            ClickFallback = i.GetBool("Connection", "ClickFallback", ClickFallback);
            AllowWrite = i.GetBool("Connection", "AllowWrite", AllowWrite);
            AutoAttach = i.GetBool("Connection", "AutoAttach", AutoAttach);

            HkEnabled = i.GetBool("Hotkeys", "Enabled", HkEnabled);
            HkApply = i.Get("Hotkeys", "Apply", HkApply);
            HkCal = i.Get("Hotkeys", "Calibrate", HkCal);
            HkStop = i.Get("Hotkeys", "Stop", HkStop);

            CalOrder = i.Get("Calibration", "Order", CalOrder);
            CalLid = i.GetBool("Calibration", "Lid", CalLid);
            CalSaveLid = i.GetBool("Calibration", "SaveLid", CalSaveLid);
            CalShutter = i.GetBool("Calibration", "Shutter", CalShutter);
            CalBg = i.GetBool("Calibration", "Background", CalBg);
            CalLidTimeout = i.GetInt("Calibration", "LidTimeoutSec", CalLidTimeout);
            CalShutterTimeout = i.GetInt("Calibration", "ShutterTimeoutSec", CalShutterTimeout);
            CalBgTimeout = i.GetInt("Calibration", "BackgroundTimeoutSec", CalBgTimeout);
            CalPause = i.GetInt("Calibration", "PauseBetweenMs", CalPause);
            CalApplyParamsFirst = i.GetBool("Calibration", "ApplyParamsFirst", CalApplyParamsFirst);

            F1Type = i.Get("Flash", "File1Type", F1Type);
            F1Dev = i.Get("Flash", "File1InDevice", F1Dev);
            F1Path = i.Get("Flash", "File1Path", F1Path);
            F2Type = i.Get("Flash", "File2Type", F2Type);
            F2Dev = i.Get("Flash", "File2InDevice", F2Dev);
            F2Path = i.Get("Flash", "File2Path", F2Path);
            UsbFilter = i.Get("Flash", "UsbFilter", UsbFilter);
            BtnReload = i.Get("Flash", "ReloadButton", BtnReload);
            BtnConnect = i.Get("Flash", "ConnectButton", BtnConnect);
            DelUsbOff = i.GetInt("Flash", "DelayUsbOff", DelUsbOff);
            DelAfterReload = i.GetInt("Flash", "DelayAfterReload", DelAfterReload);
            DelUsbOn = i.GetInt("Flash", "DelayUsbOn", DelUsbOn);
            DelAfterConnect = i.GetInt("Flash", "DelayAfterConnect", DelAfterConnect);
            FlashTimeout = i.GetInt("Flash", "TimeoutSec", FlashTimeout);
            AutoOk = i.GetBool("Flash", "AutoCloseDialogs", AutoOk);
            FlashThenCal = i.GetBool("Flash", "CalibrateAfter", FlashThenCal);

            OkWords = i.Get("Detect", "OkWords", OkWords);
            FailWords = i.Get("Detect", "FailWords", FailWords);

            LogToFile = i.GetBool("Log", "ToFile", LogToFile);
            LogCsv = i.GetBool("Log", "Csv", LogCsv);
            LogKeep = i.GetInt("Log", "KeepLines", LogKeep);
            ShowLog = i.GetBool("Log", "Show", ShowLog);
            DarkTheme = i.GetBool("Log", "DarkTheme", DarkTheme);

            UpdCheck = i.GetBool("Update", "CheckOnStart", UpdCheck);
            UpdRepo = i.Get("Update", "Repo", UpdRepo);

            ActiveProfile = i.Get("Settings", "ActiveProfile", ActiveProfile);
        }

        public void Save(Ini i)
        {
            i.Set("Settings", "ActiveProfile", ActiveProfile);

            i.Set("Connection", "WinTitle", WinTitle);
            i.Set("Connection", "StepDelay", StepDelay);
            i.Set("Connection", "PageDelay", PageDelay);
            i.Set("Connection", "ClickFallback", ClickFallback);
            i.Set("Connection", "AllowWrite", AllowWrite);
            i.Set("Connection", "AutoAttach", AutoAttach);

            i.Set("Hotkeys", "Enabled", HkEnabled);
            i.Set("Hotkeys", "Apply", HkApply);
            i.Set("Hotkeys", "Calibrate", HkCal);
            i.Set("Hotkeys", "Stop", HkStop);

            i.Set("Calibration", "Order", CalOrder);
            i.Set("Calibration", "Lid", CalLid);
            i.Set("Calibration", "SaveLid", CalSaveLid);
            i.Set("Calibration", "Shutter", CalShutter);
            i.Set("Calibration", "Background", CalBg);
            i.Set("Calibration", "LidTimeoutSec", CalLidTimeout);
            i.Set("Calibration", "ShutterTimeoutSec", CalShutterTimeout);
            i.Set("Calibration", "BackgroundTimeoutSec", CalBgTimeout);
            i.Set("Calibration", "PauseBetweenMs", CalPause);
            i.Set("Calibration", "ApplyParamsFirst", CalApplyParamsFirst);

            i.Set("Flash", "File1Type", F1Type);
            i.Set("Flash", "File1InDevice", F1Dev);
            i.Set("Flash", "File1Path", F1Path);
            i.Set("Flash", "File2Type", F2Type);
            i.Set("Flash", "File2InDevice", F2Dev);
            i.Set("Flash", "File2Path", F2Path);
            i.Set("Flash", "UsbFilter", UsbFilter);
            i.Set("Flash", "ReloadButton", BtnReload);
            i.Set("Flash", "ConnectButton", BtnConnect);
            i.Set("Flash", "DelayUsbOff", DelUsbOff);
            i.Set("Flash", "DelayAfterReload", DelAfterReload);
            i.Set("Flash", "DelayUsbOn", DelUsbOn);
            i.Set("Flash", "DelayAfterConnect", DelAfterConnect);
            i.Set("Flash", "TimeoutSec", FlashTimeout);
            i.Set("Flash", "AutoCloseDialogs", AutoOk);
            i.Set("Flash", "CalibrateAfter", FlashThenCal);

            i.Set("Detect", "OkWords", OkWords);
            i.Set("Detect", "FailWords", FailWords);

            i.Set("Log", "ToFile", LogToFile);
            i.Set("Log", "Csv", LogCsv);
            i.Set("Log", "KeepLines", LogKeep);
            i.Set("Log", "Show", ShowLog);
            i.Set("Log", "DarkTheme", DarkTheme);

            i.Set("Update", "CheckOnStart", UpdCheck);
            i.Set("Update", "Repo", UpdRepo);
        }

        public static string[] Words(string list)
        {
            List<string> r = new List<string>();
            string[] p = list.Split(new char[] { ';', ',' });
            for (int i = 0; i < p.Length; i++)
            {
                string t = p[i].Trim().ToLowerInvariant();
                if (t.Length > 0) r.Add(t);
            }
            return r.ToArray();
        }
    }

    // ================================================================= models
    public class Node
    {
        public string Page = "", Tab = "", Id = "", Kind = "", Value = "";
        public bool Enabled = true;
        public string Key { get { return Page + "|" + Tab + "|" + Id; } }
    }

    public class RowSpec
    {
        public int Row;
        public string Page = "", Tab = "", Id = "", Kind = "", Value = "";
    }

    // ================================================================= native
    public static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    }

    // ================================================================= usb
    public static class Usb
    {
        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        public static string RunPs(string command, int timeoutMs)
        {
            try
            {
                ProcessStartInfo si = new ProcessStartInfo();
                si.FileName = "powershell.exe";
                si.Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"";
                si.UseShellExecute = false; si.CreateNoWindow = true;
                si.RedirectStandardOutput = true; si.RedirectStandardError = true;
                Process p = Process.Start(si);
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return "TIMEOUT"; }
                return (o + (e.Trim().Length > 0 ? ("\nERR: " + e.Trim()) : "")).Trim();
            }
            catch (Exception ex) { return "ERR: " + ex.Message; }
        }

        public static string InstanceId(string filter)
        {
            if (filter == null || filter.Trim().Length == 0) return "";
            string c = "$d = Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like '*"
                + filter + "*' } | Select-Object -First 1; if ($d) { $d.InstanceId }";
            string r = RunPs(c, 25000);
            if (r.StartsWith("ERR") || r == "TIMEOUT") return "";
            return r.Trim();
        }

        public static string Serial(string filter)
        {
            string id = InstanceId(filter);
            if (id.Length == 0) return "";
            int i = id.LastIndexOf('\\');
            return i < 0 ? id : id.Substring(i + 1);
        }

        public static string Switch(string filter, bool on)
        {
            string verb = on ? "Enable-PnpDevice" : "Disable-PnpDevice";
            string c = "$n=0; Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like '*" + filter
                + "*' } | ForEach-Object { try { " + verb
                + " -InstanceId $_.InstanceId -Confirm:$false -ErrorAction Stop; $n++ } catch { Write-Output ('FAILED: ' + $_.Exception.Message) } }; Write-Output ('devices: ' + $n)";
            return RunPs(c, 45000);
        }
    }

    // ================================================================= theme
    public static class Theme
    {
        public static bool Dark = true;
        public static Color Bg, Panel, PanelHi, Rail, RailHi, Line, Text, Dim, Accent, AccentDim, Ok, Fail, Warn, Field, LogBg;
        public static Font F, FBold, FSmall, FTitle, FBig, FMono;

        public static void Init(bool dark)
        {
            Dark = dark;
            if (dark)
            {
                Bg = C(0x16, 0x18, 0x1D); Panel = C(0x1E, 0x21, 0x28); PanelHi = C(0x26, 0x2A, 0x33);
                Rail = C(0x0F, 0x11, 0x15); RailHi = C(0x1C, 0x20, 0x28); Line = C(0x2E, 0x33, 0x3D);
                Text = C(0xE8, 0xEA, 0xEE); Dim = C(0x95, 0x9D, 0xAA);
                Field = C(0x14, 0x16, 0x1B); LogBg = C(0x10, 0x12, 0x16);
            }
            else
            {
                Bg = C(0xF4, 0xF5, 0xF7); Panel = C(0xFF, 0xFF, 0xFF); PanelHi = C(0xEC, 0xEF, 0xF3);
                Rail = C(0x23, 0x27, 0x2F); RailHi = C(0x31, 0x36, 0x40); Line = C(0xD8, 0xDC, 0xE2);
                Text = C(0x1B, 0x1E, 0x24); Dim = C(0x62, 0x6A, 0x76);
                Field = C(0xFF, 0xFF, 0xFF); LogBg = C(0x1A, 0x1D, 0x22);
            }
            Accent = C(0x4C, 0x9A, 0xFF); AccentDim = C(0x2C, 0x63, 0xA8);
            Ok = C(0x44, 0xD0, 0x7B); Fail = C(0xFF, 0x6B, 0x6B); Warn = C(0xFF, 0xC5, 0x3D);

            string fam = "Segoe UI";
            F = new Font(fam, 9f);
            FBold = new Font(fam, 9f, FontStyle.Bold);
            FSmall = new Font(fam, 8.25f);
            FTitle = new Font(fam, 13f, FontStyle.Bold);
            FBig = new Font(fam, 10.5f, FontStyle.Bold);
            FMono = new Font("Consolas", 8.75f);
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            if (rad <= 0) { p.AddRectangle(r); return p; }
            int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ================================================================= buttons
    public enum BtnKind { Normal, Primary, Ghost, Danger, Success }

    public class TfButton : Control
    {
        public BtnKind Kind = BtnKind.Normal;
        public int Radius = 5;
        bool hover, down;

        public TfButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 30; Width = 110;
            Cursor = Cursors.Hand;
            Font = Theme.F;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent == null ? Theme.Panel : Parent.BackColor);

            Color fill, border, fg;
            switch (Kind)
            {
                case BtnKind.Primary: fill = Theme.Accent; border = Theme.Accent; fg = Color.White; break;
                case BtnKind.Danger: fill = Theme.Fail; border = Theme.Fail; fg = Color.White; break;
                case BtnKind.Success: fill = Theme.Ok; border = Theme.Ok; fg = Color.FromArgb(10, 30, 18); break;
                case BtnKind.Ghost: fill = Color.Transparent; border = Theme.Line; fg = Theme.Text; break;
                default: fill = Theme.PanelHi; border = Theme.Line; fg = Theme.Text; break;
            }
            if (!Enabled)
            {
                fill = Theme.Dark ? Color.FromArgb(40, 44, 52) : Color.FromArgb(226, 229, 234);
                border = Theme.Line; fg = Theme.Dim;
            }
            else if (down) { fill = Mix(fill, Color.Black, 0.22f); border = Mix(border, Color.Black, 0.2f); }
            else if (hover) { fill = Mix(fill, Color.White, Theme.Dark ? 0.12f : 0.06f); border = Theme.Accent; }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Round(r, Radius))
            {
                if (fill != Color.Transparent) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, r, fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (a.A == 0) a = Theme.Panel;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    public class NavItem : Control
    {
        public bool Active;
        public string Glyph = "";
        bool hover;

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 40; Cursor = Cursors.Hand; Font = Theme.F;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Active ? Theme.RailHi : (hover ? TfButton.Mix(Theme.Rail, Color.White, 0.07f) : Theme.Rail);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, 0, 0, Width, Height);
            if (Active)
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 4, 3, Height - 8);
            Color fg = Active ? Color.White : Color.FromArgb(0xB8, 0xC0, 0xCC);
            if (Glyph.Length > 0)
                TextRenderer.DrawText(g, Glyph, Font, new Rectangle(14, 0, 22, Height), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Active ? Theme.FBold : Theme.F,
                new Rectangle(40, 0, Width - 46, Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    public class Card : Panel
    {
        public string Title = "";
        public string Sub = "";
        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Parent == null ? Theme.Bg : Parent.BackColor))
                g.FillRectangle(b, 0, 0, Width, Height);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Round(r, 7))
            {
                using (SolidBrush b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Line)) g.DrawPath(pen, p);
            }
            if (Title.Length > 0)
                TextRenderer.DrawText(g, Title, Theme.FBig, new Rectangle(14, 10, Width - 28, 20), Theme.Text,
                    TextFormatFlags.Left);
            if (Sub.Length > 0)
                TextRenderer.DrawText(g, Sub, Theme.FSmall, new Rectangle(14, 30, Width - 28, 18), Theme.Dim,
                    TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    public class Banner : Control
    {
        public Color Tint = Theme.Dim;
        public string Caption = "";
        public Banner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 54;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Parent == null ? Theme.Bg : Parent.BackColor))
                g.FillRectangle(b, 0, 0, Width, Height);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Round(r, 7))
            {
                using (SolidBrush b = new SolidBrush(TfButton.Mix(Theme.Panel, Tint, 0.16f))) g.FillPath(b, p);
                using (Pen pen = new Pen(TfButton.Mix(Theme.Line, Tint, 0.5f))) g.DrawPath(pen, p);
            }
            using (SolidBrush b = new SolidBrush(Tint)) g.FillRectangle(b, 1, 6, 4, Height - 13);
            TextRenderer.DrawText(g, Caption, Theme.FSmall, new Rectangle(16, 7, Width - 24, 16), Theme.Dim, TextFormatFlags.Left);
            TextRenderer.DrawText(g, Text, Theme.FBig, new Rectangle(16, 24, Width - 24, 24), Tint,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    // ================================================================= ui helpers
    public static class Ui
    {
        public static Label Lab(Control parent, string text, int x, int y, int w, bool dim)
        {
            Label l = new Label();
            l.Text = text; l.Left = x; l.Top = y; l.Width = w; l.Height = 18;
            l.Font = Theme.F; l.ForeColor = dim ? Theme.Dim : Theme.Text; l.BackColor = Color.Transparent;
            parent.Controls.Add(l);
            return l;
        }

        public static Label Head(Control parent, string text, int x, int y, int w)
        {
            Label l = Lab(parent, text, x, y, w, false);
            l.Font = Theme.FBold;
            l.ForeColor = Theme.Accent;
            return l;
        }

        public static TextBox Box(Control parent, int x, int y, int w)
        {
            TextBox t = new TextBox();
            t.Left = x; t.Top = y; t.Width = w;
            t.Font = Theme.F; t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Theme.Field; t.ForeColor = Theme.Text;
            parent.Controls.Add(t);
            return t;
        }

        public static TextBox Multi(Control parent, int x, int y, int w, int h)
        {
            TextBox t = Box(parent, x, y, w);
            t.Multiline = true; t.Height = h; t.ScrollBars = ScrollBars.Vertical;
            return t;
        }

        public static CheckBox Chk(Control parent, string text, int x, int y, int w)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Left = x; c.Top = y; c.Width = w; c.Height = 22;
            c.Font = Theme.F; c.ForeColor = Theme.Text; c.BackColor = Color.Transparent;
            c.FlatStyle = FlatStyle.Flat;
            parent.Controls.Add(c);
            return c;
        }

        public static NumericUpDown Num(Control parent, int x, int y, int w, int mn, int mx, int val)
        {
            NumericUpDown n = new NumericUpDown();
            n.Left = x; n.Top = y; n.Width = w;
            n.Minimum = mn; n.Maximum = mx;
            n.Value = Math.Max(mn, Math.Min(mx, val));
            n.Font = Theme.F; n.BorderStyle = BorderStyle.FixedSingle;
            n.BackColor = Theme.Field; n.ForeColor = Theme.Text;
            n.TextAlign = HorizontalAlignment.Right;
            parent.Controls.Add(n);
            return n;
        }

        public static ComboBox Combo(Control parent, int x, int y, int w, bool readOnly)
        {
            ComboBox c = new ComboBox();
            c.Left = x; c.Top = y; c.Width = w;
            c.Font = Theme.F; c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Theme.Field; c.ForeColor = Theme.Text;
            c.DropDownStyle = readOnly ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
            parent.Controls.Add(c);
            return c;
        }

        public static TfButton Btn(Control parent, string text, int x, int y, int w, BtnKind kind, EventHandler h)
        {
            TfButton b = new TfButton();
            b.Text = text; b.Left = x; b.Top = y; b.Width = w; b.Kind = kind;
            if (h != null) b.Click += h;
            parent.Controls.Add(b);
            return b;
        }

        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Theme.Dark ? Theme.Field : Color.White;
            g.GridColor = Theme.Line;
            g.BorderStyle = BorderStyle.None;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.RowHeadersVisible = false;
            g.AllowUserToResizeRows = false;
            g.AllowUserToAddRows = false;
            g.ColumnHeadersHeight = 30;
            g.Font = Theme.F;

            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.PanelHi;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Dim;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.FSmall;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.PanelHi;
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Dim;

            g.DefaultCellStyle.BackColor = Theme.Dark ? Theme.Field : Color.White;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = TfButton.Mix(Theme.Field, Theme.Accent, 0.30f);
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;
            g.AlternatingRowsDefaultCellStyle.BackColor = TfButton.Mix(Theme.Field, Theme.Panel, 0.55f);
            g.AlternatingRowsDefaultCellStyle.ForeColor = Theme.Text;
            g.AlternatingRowsDefaultCellStyle.SelectionBackColor = TfButton.Mix(Theme.Field, Theme.Accent, 0.30f);
        }
    }

    // ================================================================= engine
    public class Engine
    {
        public Cfg C = new Cfg();
        public Action<string, int> Log = delegate(string s, int lvl) { };
        public volatile bool Cancel = false;

        object win;
        int pid = -1;
        string curPage = "", curTab = "";
        bool uaReported = false;

        public static readonly string[] PageNames = new string[] {
            "Main", "Capture/Record", "Image parameter", "System function", "Temperature setting" };

        static string PageFromWidget(string leaf)
        {
            if (leaf == "MenuCamera") return "Main";
            if (leaf == "MenuCapRec") return "Capture/Record";
            if (leaf == "MenuParam") return "Image parameter";
            if (leaf == "MenuOther") return "System function";
            if (leaf == "MenuTemp") return "Temperature setting";
            return "";
        }

        public static string Leaf(string id)
        {
            if (id == null) return "";
            int i = id.LastIndexOf('.');
            return i < 0 ? id : id.Substring(i + 1);
        }

        public static string KindOf(string leaf)
        {
            if (leaf.StartsWith("lineEdit")) return "text";
            if (leaf.StartsWith("spinBox") || leaf.StartsWith("doubleSpinBox")) return "number";
            if (leaf.StartsWith("horizontalSlider") || leaf.StartsWith("verticalSlider")) return "number";
            if (leaf.StartsWith("comboBox")) return "combo";
            if (leaf.StartsWith("checkBox")) return "check";
            if (leaf.StartsWith("radioButton")) return "radio";
            if (leaf.StartsWith("pushButton") || leaf.StartsWith("toolButton")) return "button";
            if (leaf.StartsWith("progressBar")) return "progress";
            return "";
        }

        void Nap(int ms)
        {
            int step = 50;
            while (ms > 0 && !Cancel) { int t = Math.Min(step, ms); Thread.Sleep(t); ms -= t; }
        }

        // ---------------- attach ----------------
        public bool Attach() { return Attach(true); }

        public bool Attach(bool verbose)
        {
            win = null; pid = -1; curPage = ""; curTab = "";
            if (!Ua.Load())
            {
                if (!uaReported) { uaReported = true; Log("UI Automation не завантажилась: " + Ua.Error, 2); }
                return false;
            }
            object root = Ua.Root();
            if (root == null) { Log("Не вдалося отримати корінь UI Automation.", 2); return false; }

            int self = 0;
            try { self = Process.GetCurrentProcess().Id; } catch { }

            List<object> kids = Ua.FindAll(root, Ua.ScopeChildren, Ua.CondTrue());
            List<object> cands = new List<object>();
            for (int i = 0; i < kids.Count; i++)
            {
                int p = Ua.Int(kids[i], "ProcessId");
                if (p == self) continue;                                  // never grab our own window
                string n = Ua.Str(kids[i], "Name");
                if (n.Length == 0) continue;
                if (n.IndexOf(C.WinTitle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                cands.Add(kids[i]);
            }
            // a Qt window first, it is almost certainly the real one
            cands.Sort(delegate(object a, object b)
            {
                int qa = Ua.Str(a, "ClassName").IndexOf("Qt", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
                int qb = Ua.Str(b, "ClassName").IndexOf("Qt", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
                return qa - qb;
            });

            for (int i = 0; i < cands.Count; i++)
            {
                win = cands[i];
                pid = Ua.Int(win, "ProcessId");
                if (Verify())
                {
                    if (verbose)
                        Log("підключено до вікна '" + Ua.Str(win, "Name") + "' (" + Ua.Str(win, "ClassName")
                            + ", pid " + pid + ")", 1);
                    return true;
                }
                if (verbose)
                    Log("вікно '" + Ua.Str(win, "Name") + "' (" + Ua.Str(win, "ClassName")
                        + ") не схоже на Thermal Cam — шукаю далі", 3);
            }
            win = null; pid = -1;
            if (verbose)
            {
                Log("Вікно Thermal Cam не знайдено. Запусти Thermal Cam і натисни «Підключитись».", 2);
                Log("Назва вікна, яку я шукаю: '" + C.WinTitle + "'. Змінити — на сторінці «Налаштування».", 0);
            }
            return false;
        }

        // The window must actually be Thermal Cam: its own widgets have to be there.
        public bool Verify()
        {
            if (win == null) return false;
            if (FindByLeaf("stackedWidget_Content") != null) return true;
            if (FindByLeaf("widget_MenuOptions") != null) return true;
            return false;
        }

        public void Diagnose()
        {
            if (!Ua.Load()) { Log("UI Automation не завантажилась: " + Ua.Error, 2); return; }
            int self = 0;
            try { self = Process.GetCurrentProcess().Id; } catch { }
            List<object> kids = Ua.FindAll(Ua.Root(), Ua.ScopeChildren, Ua.CondTrue());
            Log("── вікна верхнього рівня (" + kids.Count + ") ──", 0);
            for (int i = 0; i < kids.Count; i++)
            {
                string n = Ua.Str(kids[i], "Name");
                if (n.Trim().Length == 0) continue;
                int p = Ua.Int(kids[i], "ProcessId");
                string pn = "";
                try { pn = Process.GetProcessById(p).ProcessName; } catch { }
                Log("   " + (p == self ? "[я] " : "    ") + "pid " + p + "  " + pn
                    + "  [" + Ua.Str(kids[i], "ClassName") + "]  " + n, p == self ? 3 : 0);
            }
            if (win != null)
            {
                List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondTrue());
                Log("── у підключеному вікні елементів: " + all.Count + " ──", 0);
                int shown = 0;
                for (int i = 0; i < all.Count && shown < 25; i++)
                {
                    string id = Ua.Str(all[i], "AutomationId");
                    if (id.Length == 0) continue;
                    Log("   " + Ua.CtrlName(all[i]) + "  " + id + "   '" + Ua.Str(all[i], "Name") + "'", 0);
                    shown++;
                }
            }
            else Log("Зараз нічого не підключено.", 3);
        }

        public bool Ready()
        {
            if (win == null) return Attach();
            if (Ua.Str(win, "Name").Length == 0) return Attach();
            if (!Verify()) { Log("підключене вікно більше не відповідає — переприв'язуюсь", 3); return Attach(); }
            return true;
        }

        public int Pid { get { return pid; } }

        public void Focus()
        {
            Ua.SetFocus(win);
            try
            {
                int h = Ua.Int(win, "NativeWindowHandle");
                if (h != 0) { Native.ShowWindow(new IntPtr(h), 9); Native.SetForegroundWindow(new IntPtr(h)); }
            }
            catch { }
        }

        public string ProductType()
        {
            object e = FindByLeaf("label_CurProductType");
            return e == null ? "" : Ua.Str(e, "Name").Trim();
        }

        // ---------------- find ----------------
        public object FindByLeaf(string leaf)
        {
            if (win == null || leaf == null || leaf.Length == 0) return null;
            object c = Ua.CondProp("AutomationId", leaf);
            object r = Ua.FindFirst(win, Ua.ScopeDescendants, c);
            if (r != null) return r;
            List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondTrue());
            for (int i = 0; i < all.Count; i++)
                if (Leaf(Ua.Str(all[i], "AutomationId")) == leaf) return all[i];
            return null;
        }

        public object FindButtonByName(string name)
        {
            if (win == null || name == null || name.Trim().Length == 0) return null;
            name = name.Trim();
            List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondCtrl("Button"));
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(Ua.Str(all[i], "Name").Trim(), name, StringComparison.OrdinalIgnoreCase)) return all[i];
            for (int i = 0; i < all.Count; i++)
                if (Ua.Str(all[i], "Name").IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return all[i];
            return null;
        }

        public List<string> AllButtonNames()
        {
            List<string> res = new List<string>();
            if (win == null) return res;
            List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondCtrl("Button"));
            for (int i = 0; i < all.Count; i++)
            {
                string n = Ua.Str(all[i], "Name").Trim();
                if (n.Length > 0 && !res.Contains(n)) res.Add(n);
            }
            res.Sort();
            return res;
        }

        public static bool En(object el) { return Ua.Bool(el, "IsEnabled"); }

        public static string ReadValue(object el)
        {
            string v = Ua.ValueGet(el);
            if (v != null) return v;
            double[] r = Ua.RangeGet(el);
            if (r != null) return r[0].ToString("0.###", CultureInfo.InvariantCulture);
            int t = Ua.ToggleState(el);
            if (t >= 0) return t == 1 ? "1" : "0";
            if (Ua.Has(el, "SelectionItem")) return Ua.IsSelected(el) ? "1" : "0";
            return Ua.Str(el, "Name");
        }

        // ---------------- navigation ----------------
        public string CurrentPage()
        {
            object st = FindByLeaf("stackedWidget_Content");
            if (st == null) return "";
            object c = Ua.FirstChild(st);
            while (c != null)
            {
                string p = PageFromWidget(Leaf(Ua.Str(c, "AutomationId")));
                if (p.Length > 0) return p;
                c = Ua.NextSibling(c);
            }
            return "";
        }

        public bool GoPage(string page)
        {
            if (page == null || page.Length == 0) return true;
            if (curPage == page) return true;
            if (CurrentPage() == page) { curPage = page; return true; }
            object b = FindButtonByName(page);
            if (b == null) { Log("Сторінка '" + page + "': кнопку меню не знайдено.", 2); return false; }
            if (!En(b)) { Log("Сторінка '" + page + "' недоступна (кнопка заблокована).", 3); return false; }
            Act(b);
            Nap(C.PageDelay);
            curPage = CurrentPage(); curTab = "";
            if (curPage != page) { Log("Не перейшло на '" + page + "' (зараз '" + curPage + "').", 2); return false; }
            return true;
        }

        object TabBar()
        {
            if (win == null) return null;
            List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondCtrl("Tab"));
            return all.Count > 0 ? all[0] : null;
        }

        public List<string> TabNames()
        {
            List<string> res = new List<string>();
            object bar = TabBar();
            if (bar == null) return res;
            List<object> items = Ua.FindAll(bar, Ua.ScopeChildren, Ua.CondCtrl("TabItem"));
            for (int i = 0; i < items.Count; i++)
            {
                string n = Ua.Str(items[i], "Name").Trim();
                if (n.Length > 0) res.Add(n);
            }
            return res;
        }

        public bool GoTab(string tab)
        {
            if (tab == null || tab.Length == 0) return true;
            if (curTab == tab) return true;
            object bar = TabBar();
            if (bar == null) { Log("На цій сторінці вкладок немає.", 3); return false; }
            if (Ua.Str(bar, "Name").Trim() == tab) { curTab = tab; return true; }
            object item = null;
            List<object> items = Ua.FindAll(bar, Ua.ScopeChildren, Ua.CondCtrl("TabItem"));
            for (int i = 0; i < items.Count; i++)
                if (Ua.Str(items[i], "Name").Trim() == tab) { item = items[i]; break; }
            if (item == null) { Log("Вкладку '" + tab + "' не знайдено.", 2); return false; }

            bool ok = Ua.SelectItem(item).Length == 0;
            if (!ok) ok = Ua.InvokeIt(item).Length == 0;
            if (!ok && C.ClickFallback) ok = ClickCenter(item);
            Nap(C.PageDelay);
            object bar2 = TabBar();
            curTab = bar2 == null ? "" : Ua.Str(bar2, "Name").Trim();
            if (curTab != tab) { Log("Вкладка не перемкнулась на '" + tab + "' (зараз '" + curTab + "').", 2); return false; }
            return true;
        }

        // ---------------- act ----------------
        public bool ClickCenter(object el)
        {
            if (!C.ClickFallback) return false;
            double[] r = Ua.Rect(el);
            if (r == null || r[2] <= 0 || r[3] <= 0) return false;
            try
            {
                Native.POINT old;
                bool got = Native.GetCursorPos(out old);
                int x = (int)(r[0] + r[2] / 2), y = (int)(r[1] + r[3] / 2);
                Native.SetCursorPos(x, y);
                Thread.Sleep(40);
                Native.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                Native.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(40);
                if (got) Native.SetCursorPos(old.X, old.Y);
                return true;
            }
            catch { return false; }
        }

        public bool Act(object el)
        {
            if (el == null) return false;
            if (Ua.InvokeIt(el).Length == 0) return true;
            return ClickCenter(el);
        }

        public bool InvokeByLeaf(string leaf)
        {
            object e = FindByLeaf(leaf);
            if (e == null) { Log("Кнопку " + leaf + " не знайдено.", 2); return false; }
            if (!En(e)) { Log("Кнопка " + leaf + " заблокована.", 2); return false; }
            bool ok = Act(e);
            Log(ok ? ("натиснуто " + leaf) : ("не вдалося натиснути " + leaf), ok ? 1 : 2);
            return ok;
        }

        public static bool IsTrue(string v)
        {
            if (v == null) return false;
            v = v.Trim().ToLowerInvariant();
            return v == "1" || v == "true" || v == "on" || v == "yes" || v == "так" || v == "+" || v == "x";
        }

        public string SetByKind(object el, string kind, string val)
        {
            if (el == null) return "елемент не знайдено";
            if (!En(el)) return "заблоковано";
            if (kind == "check") return SetToggle(el, IsTrue(val));
            if (kind == "radio")
            {
                if (!IsTrue(val)) return "";
                string e = Ua.SelectItem(el);
                if (e.Length == 0) return "";
                return Act(el) ? "" : e;
            }
            if (kind == "combo") return SetCombo(el, val);
            return SetText(el, val);
        }

        string SetToggle(object el, bool want)
        {
            int st = Ua.ToggleState(el);
            if (st < 0) return "немає TogglePattern";
            for (int i = 0; i < 3; i++)
            {
                st = Ua.ToggleState(el);
                if ((st == 1) == want) return "";
                string e = Ua.Toggle(el);
                if (e.Length > 0) return e;
                Nap(C.StepDelay);
            }
            return (Ua.ToggleState(el) == 1) == want ? "" : "не перемкнулось";
        }

        string SetText(object el, string val)
        {
            if (Ua.Has(el, "Value") && !Ua.ValueReadOnly(el))
            {
                string e = Ua.ValueSet(el, val);
                if (e.Length == 0) { Nap(C.StepDelay); return ""; }
            }
            double[] rg = Ua.RangeGet(el);
            if (rg != null)
            {
                double d;
                if (double.TryParse(val.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out d))
                {
                    if (d < rg[1] || d > rg[2])
                        return "поза межами (" + rg[1].ToString("0.###", CultureInfo.InvariantCulture)
                             + ".." + rg[2].ToString("0.###", CultureInfo.InvariantCulture) + ")";
                    string e = Ua.RangeSet(el, d);
                    if (e.Length == 0) { Nap(C.StepDelay); return ""; }
                    return e;
                }
                return "не число: '" + val + "'";
            }
            if (!C.ClickFallback) return "значення не записується";
            try
            {
                Ua.SetFocus(el);
                Thread.Sleep(90);
                SendKeys.SendWait("^a");
                SendKeys.SendWait(EscapeKeys(val));
                SendKeys.SendWait("{TAB}");
                Nap(C.StepDelay);
                return "";
            }
            catch (Exception ex) { return ex.Message; }
        }

        static string EscapeKeys(string s)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ("+^%~(){}[]".IndexOf(c) >= 0) sb.Append('{').Append(c).Append('}');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        string SetCombo(object el, string val)
        {
            string cur = ReadValue(el);
            if (string.Equals((cur ?? "").Trim(), val.Trim(), StringComparison.OrdinalIgnoreCase)) return "";
            if (Ua.Has(el, "ExpandCollapse"))
            {
                Ua.Expand(el, true);
                Nap(280);
                object item = FindListItem(val);
                if (item != null)
                {
                    bool ok = Ua.SelectItem(item).Length == 0;
                    if (!ok) ok = Act(item);
                    Nap(C.StepDelay * 2);
                    if (ok) return "";
                }
                Ua.Expand(el, false);
            }
            string e = Ua.ValueSet(el, val);
            if (e.Length == 0) { Nap(C.StepDelay); return ""; }
            return "у списку немає '" + val + "'";
        }

        object FindListItem(string name)
        {
            object c = Ua.CondAnd(Ua.CondCtrl("ListItem"), Ua.CondProp("Name", name));
            if (c == null) return null;
            object r = Ua.FindFirst(win, Ua.ScopeDescendants, c);
            if (r != null) return r;
            List<object> kids = Ua.FindAll(Ua.Root(), Ua.ScopeChildren, Ua.CondTrue());
            for (int i = 0; i < kids.Count; i++)
            {
                if (Ua.Int(kids[i], "ProcessId") != pid) continue;
                r = Ua.FindFirst(kids[i], Ua.ScopeDescendants, c);
                if (r != null) return r;
            }
            return null;
        }

        // ---------------- scan ----------------
        public List<Node> Scan()
        {
            List<Node> res = new List<Node>();
            if (!Ready()) return res;
            List<string> done = new List<string>();
            for (int pass = 0; pass < 2 && !Cancel; pass++)
            {
                for (int i = 0; i < PageNames.Length && !Cancel; i++)
                {
                    string page = PageNames[i];
                    if (done.Contains(page)) continue;
                    object b = FindButtonByName(page);
                    if (b == null) continue;
                    bool en = En(b);
                    string now = CurrentPage();
                    if (!en && now != page)
                    {
                        if (pass == 1) Log("сторінка '" + page + "' недоступна — пропущено", 3);
                        continue;
                    }
                    if (en) { Act(b); Nap(C.PageDelay); }
                    curPage = CurrentPage(); curTab = "";
                    done.Add(page);
                    Log("сканую: " + page, 0);

                    List<string> tabs = TabNames();
                    if (tabs.Count == 0) Collect(res, page, "");
                    else
                        for (int t = 0; t < tabs.Count && !Cancel; t++)
                        {
                            if (!GoTab(tabs[t])) continue;
                            Nap(C.StepDelay * 2);
                            Log("   вкладка: " + tabs[t], 0);
                            Collect(res, page, tabs[t]);
                        }
                }
            }
            Log("знайдено полів: " + res.Count, 1);
            return res;
        }

        void Collect(List<Node> res, string page, string tab)
        {
            List<object> all = Ua.FindAll(win, Ua.ScopeDescendants, Ua.CondTrue());
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            for (int j = 0; j < res.Count; j++)
                if (res[j].Page == page && res[j].Tab == tab) seen[res[j].Id] = true;
            for (int i = 0; i < all.Count; i++)
            {
                string id = Ua.Str(all[i], "AutomationId");
                if (id.Length == 0) continue;
                string leaf = Leaf(id);
                string kind = KindOf(leaf);
                if (kind.Length == 0 || kind == "button" || kind == "progress") continue;
                if (seen.ContainsKey(leaf)) continue;
                seen[leaf] = true;
                Node n = new Node();
                n.Page = page; n.Tab = tab; n.Id = leaf; n.Kind = kind;
                n.Enabled = En(all[i]);
                n.Value = ReadValue(all[i]) ?? "";
                res.Add(n);
            }
        }

        // ---------------- messages ----------------
        List<object> PopupWindows()
        {
            List<object> wins = new List<object>();
            if (win == null) return wins;
            List<object> kids = Ua.FindAll(win, Ua.ScopeChildren, Ua.CondCtrl("Window"));
            for (int i = 0; i < kids.Count; i++) wins.Add(kids[i]);
            int myH = Ua.Int(win, "NativeWindowHandle");
            List<object> tops = Ua.FindAll(Ua.Root(), Ua.ScopeChildren, Ua.CondTrue());
            for (int i = 0; i < tops.Count; i++)
            {
                if (Ua.Int(tops[i], "ProcessId") != pid) continue;
                if (Ua.Int(tops[i], "NativeWindowHandle") == myH) continue;
                wins.Add(tops[i]);
            }
            return wins;
        }

        static bool IsNoise(string leaf)
        {
            return leaf == "label_InfoBar" || leaf == "label_RecTime" || leaf == "label_DisplayBase"
                || leaf == "label_OperationArea" || leaf == "label_Title" || leaf == "label_CurProductType"
                || leaf == "label_VersionInfo";
        }

        public List<string> Messages()
        {
            List<string> res = new List<string>();
            List<object> wins = PopupWindows();
            for (int i = 0; i < wins.Count; i++)
            {
                List<object> texts = Ua.FindAll(wins[i], Ua.ScopeDescendants, Ua.CondCtrl("Text"));
                for (int j = 0; j < texts.Count; j++)
                {
                    string nm = Ua.Str(texts[j], "Name").Trim();
                    if (nm.Length == 0) continue;
                    if (IsNoise(Leaf(Ua.Str(texts[j], "AutomationId")))) continue;
                    if (!res.Contains(nm)) res.Add(nm);
                }
                string wn = Ua.Str(wins[i], "Name").Trim();
                if (wn.Length > 0 && wn != C.WinTitle && !res.Contains(wn)) res.Add(wn);
            }
            return res;
        }

        public bool LooksOk(string s)
        {
            string t = s.ToLowerInvariant();
            string[] w = Cfg.Words(C.OkWords);
            for (int i = 0; i < w.Length; i++) if (t.Contains(w[i])) return true;
            return false;
        }

        public bool LooksFail(string s)
        {
            string t = s.ToLowerInvariant();
            string[] w = Cfg.Words(C.FailWords);
            for (int i = 0; i < w.Length; i++) if (t.Contains(w[i])) return true;
            return false;
        }

        public bool CloseDialog()
        {
            string[] oks = new string[] { "OK", "ОК", "Ok", "Yes", "Confirm", "Close", "Закрити" };
            List<object> wins = PopupWindows();
            for (int i = 0; i < wins.Count; i++)
            {
                List<object> btns = Ua.FindAll(wins[i], Ua.ScopeDescendants, Ua.CondCtrl("Button"));
                for (int j = 0; j < btns.Count; j++)
                {
                    string n = Ua.Str(btns[j], "Name").Trim();
                    for (int k = 0; k < oks.Length; k++)
                        if (string.Equals(n, oks[k], StringComparison.OrdinalIgnoreCase))
                            if (Act(btns[j])) { Log("закрито діалог '" + n + "'", 0); return true; }
                }
            }
            return false;
        }

        // Fires an operation and waits. Returns the message that decided it ("" = none).
        // A group that the app disables while busy is the primary end-of-operation signal.
        public string Wait(string groupLeaf, int busyMs, int maxMs, out bool wentBusy)
        {
            wentBusy = false;
            List<string> seen = Messages();
            DateTime t0 = DateTime.UtcNow;
            if (groupLeaf != null && groupLeaf.Length > 0)
            {
                while ((DateTime.UtcNow - t0).TotalMilliseconds < busyMs && !Cancel)
                {
                    object g = FindByLeaf(groupLeaf);
                    if (g != null && !En(g)) { wentBusy = true; break; }
                    string m = Fresh(seen);
                    if (m.Length > 0) return m;
                    Nap(200);
                }
            }
            t0 = DateTime.UtcNow;
            while ((DateTime.UtcNow - t0).TotalMilliseconds < maxMs && !Cancel)
            {
                string m = Fresh(seen);
                if (m.Length > 0) return m;
                if (wentBusy && groupLeaf != null && groupLeaf.Length > 0)
                {
                    object g = FindByLeaf(groupLeaf);
                    if (g != null && En(g))
                    {
                        for (int i = 0; i < 15 && !Cancel; i++)
                        {
                            string m2 = Fresh(seen);
                            if (m2.Length > 0) return m2;
                            Nap(200);
                        }
                        return "";
                    }
                }
                Nap(250);
            }
            return "";
        }

        string Fresh(List<string> seen)
        {
            List<string> now = Messages();
            string hit = "";
            for (int i = 0; i < now.Count; i++)
            {
                if (seen.Contains(now[i])) continue;
                seen.Add(now[i]);
                bool f = LooksFail(now[i]), o = LooksOk(now[i]);
                if (f || o) { if (hit.Length == 0 || f) hit = now[i]; }
                else Log("повідомлення: " + now[i], 0);
            }
            return hit;
        }

        public double Progress(string leaf)
        {
            object e = FindByLeaf(leaf);
            if (e == null) return -1;
            double[] r = Ua.RangeGet(e);
            return r == null ? -1 : r[0];
        }
    }

    // ================================================================= main window
    public class MainForm : Form
    {
        const int HK_APPLY = 9001, HK_CAL = 9002, HK_STOP = 9003;

        string dir, iniPath, scanPath, logPath, csvPath;
        Ini ini;
        Cfg cfg = new Cfg();
        Engine eng = new Engine();
        volatile bool busy = false;
        string lastSerial = "", lastProduct = "";
        bool hkOn = false;

        // chrome
        Panel rail, railBottom, main, header, logPanel, host;
        Label lblPageTitle, lblPageSub, lblConn, lblModel, lblSn, lblAdminRail;
        NavItem[] nav;
        Panel[] pages;
        int current = -1;
        TfButton btnStop, btnAttachRail;
        CheckBox chkAllow;
        RichTextBox log;

        // params page
        DataGridView grid; ComboBox cmbProfile; TextBox txtFilter; CheckBox chkOnlyPicked;
        TfButton bScan, bRead, bApply;

        // calibration page
        CheckBox cLid, cSaveLid, cShutter, cBg, cParamsFirst;
        NumericUpDown nLidT, nShutT, nBgT, nPause;
        ListBox lstOrder; Banner calBanner; TfButton bCal;

        // flash page
        TextBox f1t, f1d, f1p, f2t, f2d, f2p, txtUsb;
        ComboBox cbReload, cbConnect;
        NumericUpDown nOff, nAfterRel, nOn, nAfterCon, nFlashT;
        CheckBox chkAutoOk, chkCalAfter;
        TfButton bFlash, bUsbTest;
        Banner flashBanner;
        ProgressBar flashBar;

        // settings page
        TextBox sWin, sOk, sFail;
        NumericUpDown sStep, sPage, sKeep;
        CheckBox sClick, sAuto, sHk, sLogFile, sCsv, sShowLog, sDark;
        ComboBox sHkApply, sHkCal, sHkStop;
        TextBox sRepo; CheckBox sUpd;

        static readonly string[] StepIds = new string[] { "lid", "shutter", "background" };

        public MainForm()
        {
            dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.IsNullOrEmpty(dir)) dir = Directory.GetCurrentDirectory();
            iniPath = Path.Combine(dir, "ThermalFill.ini");
            scanPath = Path.Combine(dir, "ThermalFill-scan.ini");
            logPath = Path.Combine(dir, "ThermalFill-log.txt");
            csvPath = Path.Combine(dir, "ThermalFill-cameras.csv");

            ini = Ini.Load(iniPath);
            cfg.Load(ini);
            Theme.Init(cfg.DarkTheme);
            eng.C = cfg;
            eng.Log = EngLog;

            Text = "ThermalFill";
            ClientSize = new Size(1220, 900);
            MinimumSize = new Size(1060, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.F;
            DoubleBuffered = true;

            BuildMain();
            BuildRail();

            PushCfgToUi();
            LoadScanCache();
            LoadProfiles();
            ApplyProfile(cfg.ActiveProfile);
            Show(0);

            Info("ThermalFill готовий. Папка: " + dir, 0);
            Info(Usb.IsAdmin() ? "права адміністратора: є" : "права адміністратора: немає (USB-перепідключення недоступне)",
                 Usb.IsAdmin() ? 1 : 3);
            try { if (cfg.HkEnabled) RegisterHotkeys(); }
            catch (Exception ex) { Info("гарячі клавіші недоступні: " + ex.Message, 3); }

            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 700;
            t.Tick += delegate(object s, EventArgs e)
            {
                t.Stop(); t.Dispose();
                if (cfg.AutoAttach) DoAttach(true);
            };
            t.Start();

            System.Windows.Forms.Timer t2 = new System.Windows.Forms.Timer();
            t2.Interval = 6000;
            t2.Tick += delegate { PollStatus(); };
            t2.Start();
        }

        // ---------------- chrome ----------------
        void BuildMain()
        {
            main = new Panel(); main.Dock = DockStyle.Fill; main.BackColor = Theme.Bg;

            host = new Panel(); host.Dock = DockStyle.Fill; host.BackColor = Theme.Bg;
            host.Padding = new Padding(16, 12, 16, 8);

            header = new Panel(); header.Dock = DockStyle.Top; header.Height = 62; header.BackColor = Theme.Bg;
            lblPageTitle = new Label();
            lblPageTitle.Left = 18; lblPageTitle.Top = 10; lblPageTitle.Width = 520; lblPageTitle.Height = 26;
            lblPageTitle.Font = Theme.FTitle; lblPageTitle.ForeColor = Theme.Text; lblPageTitle.BackColor = Color.Transparent;
            lblPageSub = new Label();
            lblPageSub.Left = 20; lblPageSub.Top = 36; lblPageSub.Width = 900; lblPageSub.Height = 18;
            lblPageSub.Font = Theme.FSmall; lblPageSub.ForeColor = Theme.Dim; lblPageSub.BackColor = Color.Transparent;
            header.Controls.Add(lblPageTitle);
            header.Controls.Add(lblPageSub);

            chkAllow = new CheckBox();
            chkAllow.Text = "дозволити запис у камеру";
            chkAllow.Font = Theme.F; chkAllow.ForeColor = Theme.Warn; chkAllow.BackColor = Color.Transparent;
            chkAllow.FlatStyle = FlatStyle.Flat;
            chkAllow.Width = 210; chkAllow.Height = 22;
            chkAllow.CheckedChanged += delegate { cfg.AllowWrite = chkAllow.Checked; };
            header.Controls.Add(chkAllow);

            btnStop = new TfButton();
            btnStop.Text = "СТОП"; btnStop.Width = 90; btnStop.Kind = BtnKind.Danger; btnStop.Enabled = false;
            btnStop.Click += delegate
            {
                eng.Cancel = true;
                Info("СТОП: зупиняю після поточного кроку…", 3);
            };
            header.Controls.Add(btnStop);

            header.Resize += delegate
            {
                btnStop.Left = header.Width - btnStop.Width - 18;
                btnStop.Top = 17;
                chkAllow.Left = btnStop.Left - chkAllow.Width - 16;
                chkAllow.Top = 21;
            };

            BuildLog();

            main.Controls.Add(host);
            main.Controls.Add(header);
            main.Controls.Add(logPanel);
            Controls.Add(main);

            pages = new Panel[4];
            pages[0] = PageParams();
            pages[1] = PageCal();
            pages[2] = PageFlash();
            pages[3] = PageSettings();
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Dock = DockStyle.Fill;
                pages[i].Visible = false;
                host.Controls.Add(pages[i]);
            }
        }

        void BuildLog()
        {
            logPanel = new Panel();
            logPanel.Dock = DockStyle.Bottom;
            logPanel.Height = 180;
            logPanel.BackColor = Theme.Bg;
            logPanel.Padding = new Padding(16, 0, 16, 12);

            Panel bar = new Panel();
            bar.Dock = DockStyle.Top; bar.Height = 30; bar.BackColor = Theme.Bg;
            Ui.Head(bar, "ЖУРНАЛ", 2, 8, 90);
            Ui.Btn(bar, "очистити", 96, 2, 86, BtnKind.Ghost, delegate { log.Clear(); }).Height = 24;
            Ui.Btn(bar, "файл журналу", 188, 2, 110, BtnKind.Ghost, delegate { Open(logPath); }).Height = 24;
            Ui.Btn(bar, "звіт CSV", 302, 2, 86, BtnKind.Ghost, delegate { Open(csvPath); }).Height = 24;

            log = new RichTextBox();
            log.Dock = DockStyle.Fill;
            log.ReadOnly = true; log.BorderStyle = BorderStyle.None;
            log.BackColor = Theme.LogBg; log.ForeColor = Color.FromArgb(0xC9, 0xD1, 0xDB);
            log.Font = Theme.FMono;
            log.WordWrap = false;
            log.ScrollBars = RichTextBoxScrollBars.Both;

            Panel wrap = new Panel();
            wrap.Dock = DockStyle.Fill; wrap.BackColor = Theme.Line; wrap.Padding = new Padding(1);
            wrap.Controls.Add(log);

            logPanel.Controls.Add(wrap);
            logPanel.Controls.Add(bar);
        }

        void BuildRail()
        {
            rail = new Panel();
            rail.Dock = DockStyle.Left; rail.Width = 212; rail.BackColor = Theme.Rail;

            Label t = new Label();
            t.Text = "ThermalFill"; t.Left = 18; t.Top = 20; t.Width = 180; t.Height = 24;
            t.Font = new Font("Segoe UI", 14f, FontStyle.Bold); t.ForeColor = Color.White; t.BackColor = Color.Transparent;
            Label s = new Label();
            s.Text = "накладка для Thermal Cam"; s.Left = 19; s.Top = 45; s.Width = 190; s.Height = 16;
            s.Font = Theme.FSmall; s.ForeColor = Color.FromArgb(0x7D, 0x87, 0x95); s.BackColor = Color.Transparent;
            rail.Controls.Add(t); rail.Controls.Add(s);

            string[] names = new string[] { "Параметри", "Калібрування", "Прошивка", "Налаштування" };
            string[] glyphs = new string[] { "▤", "◎", "⇅", "⚙" };
            nav = new NavItem[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                NavItem n = new NavItem();
                n.Text = names[i]; n.Glyph = glyphs[i];
                n.Left = 0; n.Top = 86 + i * 42; n.Width = rail.Width;
                int idx = i;
                n.Click += delegate { Show(idx); };
                rail.Controls.Add(n);
                nav[i] = n;
            }

            railBottom = new Panel();
            railBottom.Dock = DockStyle.Bottom; railBottom.Height = 164; railBottom.BackColor = Theme.Rail;

            Label hd = new Label();
            hd.Text = "КАМЕРА"; hd.Left = 18; hd.Top = 10; hd.Width = 120; hd.Height = 16;
            hd.Font = Theme.FSmall; hd.ForeColor = Color.FromArgb(0x6E, 0x78, 0x86); hd.BackColor = Color.Transparent;
            railBottom.Controls.Add(hd);

            lblConn = RailLine(railBottom, "● не підключено", 30, Theme.Fail);
            lblModel = RailLine(railBottom, "модель: —", 50, Color.FromArgb(0xB8, 0xC0, 0xCC));
            lblSn = RailLine(railBottom, "S/N: —", 68, Color.FromArgb(0xB8, 0xC0, 0xCC));
            lblAdminRail = RailLine(railBottom, "", 86, Theme.Warn);

            btnAttachRail = new TfButton();
            btnAttachRail.Text = "Підключитись"; btnAttachRail.Left = 18; btnAttachRail.Top = 116;
            btnAttachRail.Width = 176; btnAttachRail.Kind = BtnKind.Primary;
            btnAttachRail.Click += delegate { DoAttach(false); };
            railBottom.Controls.Add(btnAttachRail);

            rail.Controls.Add(railBottom);
            Controls.Add(rail);
        }

        Label RailLine(Control parent, string text, int top, Color c)
        {
            Label l = new Label();
            l.Text = text; l.Left = 18; l.Top = top; l.Width = 184; l.Height = 18;
            l.Font = Theme.FSmall; l.ForeColor = c; l.BackColor = Color.Transparent;
            l.AutoEllipsis = true;
            parent.Controls.Add(l);
            return l;
        }

        static readonly string[] PageTitles = new string[] { "Параметри", "Калібрування", "Прошивка", "Налаштування" };
        static readonly string[] PageSubs = new string[] {
            "Галочка = поле буде записано. Поля без галочки не змінюються.",
            "Lid / шатер / фон. Кінець операції визначається автоматично, результат читається з вікна програми.",
            "Два файли з перепідключенням камери між ними.",
            "Усі налаштування програми. Зберігаються у ThermalFill.ini поруч із .exe." };

        void Show(int idx)
        {
            if (idx < 0 || idx >= pages.Length) return;
            current = idx;
            for (int i = 0; i < pages.Length; i++) { pages[i].Visible = i == idx; nav[i].Active = i == idx; nav[i].Invalidate(); }
            lblPageTitle.Text = PageTitles[idx];
            lblPageSub.Text = PageSubs[idx];
            string hk = idx == 0 ? cfg.HkApply : (idx == 1 ? cfg.HkCal : "");
            if (hk.Length > 0 && hk != "—" && cfg.HkEnabled) lblPageSub.Text += "   •   гаряча клавіша: " + hk;
        }

        void Open(string path)
        {
            try
            {
                if (!File.Exists(path)) { Info("файлу ще немає: " + Path.GetFileName(path), 3); return; }
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { Info("відкрити не вдалося: " + ex.Message, 2); }
        }

        // ---------------- logging ----------------
        void EngLog(string s, int lvl) { Info(s, lvl); }

        public void Info(string s, int lvl)
        {
            if (cfg.LogToFile)
            {
                try { File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + "\r\n", new UTF8Encoding(true)); }
                catch { }
            }
            if (log == null) return;
            if (log.InvokeRequired) { try { log.BeginInvoke(new MethodInvoker(delegate { Append(s, lvl); })); } catch { } }
            else Append(s, lvl);
        }

        void Append(string s, int lvl)
        {
            if (log.Lines.Length > Math.Max(200, cfg.LogKeep)) log.Clear();
            Color c = Color.FromArgb(0xC9, 0xD1, 0xDB);
            if (lvl == 1) c = Theme.Ok;
            else if (lvl == 2) c = Theme.Fail;
            else if (lvl == 3) c = Theme.Warn;
            log.SelectionStart = log.TextLength;
            log.SelectionLength = 0;
            log.SelectionColor = Color.FromArgb(0x5E, 0x68, 0x76);
            log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  ");
            log.SelectionColor = c;
            log.AppendText(s + "\n");
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
        }

        void Csv(string op, string result)
        {
            if (!cfg.LogCsv) return;
            try
            {
                if (!File.Exists(csvPath))
                    File.WriteAllText(csvPath, "time;serial;product;profile;operation;result\r\n", new UTF8Encoding(true));
                File.AppendAllText(csvPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ";" + lastSerial + ";" + lastProduct + ";"
                    + cfg.ActiveProfile + ";" + op + ";" + result.Replace(";", ",") + "\r\n",
                    new UTF8Encoding(true));
            }
            catch (Exception ex) { Info("CSV: " + ex.Message, 2); }
        }

        // ================================================= page: parameters
        Panel PageParams()
        {
            Panel p = new Panel(); p.BackColor = Theme.Bg;

            Panel bar = new Panel(); bar.Dock = DockStyle.Top; bar.Height = 84; bar.BackColor = Theme.Bg;

            Ui.Lab(bar, "Профіль", 0, 6, 54, true);
            cmbProfile = Ui.Combo(bar, 56, 2, 180, true);
            cmbProfile.SelectedIndexChanged += delegate
            {
                if (cmbProfile.SelectedItem == null) return;
                cfg.ActiveProfile = cmbProfile.Text;
                ApplyProfile(cfg.ActiveProfile);
                if (current == 0) Show(0);
            };
            Ui.Btn(bar, "новий", 244, 1, 74, BtnKind.Ghost, delegate { NewProfile(false); }).Height = 26;
            Ui.Btn(bar, "копія", 322, 1, 74, BtnKind.Ghost, delegate { NewProfile(true); }).Height = 26;
            Ui.Btn(bar, "зберегти", 400, 1, 84, BtnKind.Normal, delegate { SaveProfile(); }).Height = 26;
            Ui.Btn(bar, "видалити", 488, 1, 84, BtnKind.Ghost, delegate { DelProfile(); }).Height = 26;

            Ui.Lab(bar, "Фільтр", 596, 6, 46, true);
            txtFilter = Ui.Box(bar, 644, 2, 180);
            txtFilter.TextChanged += delegate { Refilter(); };
            chkOnlyPicked = Ui.Chk(bar, "лише вибрані", 834, 3, 120);
            chkOnlyPicked.ForeColor = Theme.Dim;
            chkOnlyPicked.CheckedChanged += delegate { Refilter(); };

            bScan = Ui.Btn(bar, "Сканувати камеру", 0, 44, 160, BtnKind.Primary, delegate { DoScan(); });
            bRead = Ui.Btn(bar, "Прочитати значення", 168, 44, 160, BtnKind.Normal, delegate { DoRead(); });
            bApply = Ui.Btn(bar, "ЗАСТОСУВАТИ", 336, 44, 170, BtnKind.Success, delegate { DoApply(); });
            bApply.Font = Theme.FBold;
            Ui.Btn(bar, "вибрати все", 514, 44, 104, BtnKind.Ghost, delegate { SetAll(true); });
            Ui.Btn(bar, "зняти все", 622, 44, 94, BtnKind.Ghost, delegate { SetAll(false); });
            Ui.Btn(bar, "значення → профіль", 720, 44, 160, BtnKind.Ghost, delegate { CopyCurrentIntoValues(); });

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.AllowUserToDeleteRows = true;
            Ui.StyleGrid(grid);

            DataGridViewCheckBoxColumn c0 = new DataGridViewCheckBoxColumn();
            c0.HeaderText = ""; c0.Width = 34; grid.Columns.Add(c0);
            GCol("Сторінка", 118, true);
            GCol("Вкладка", 118, true);
            GCol("Поле", 210, true);
            GCol("Тип", 62, true);
            GCol("Значення", 118, false);
            GCol("Зараз", 118, true);
            DataGridViewTextBoxColumn st = new DataGridViewTextBoxColumn();
            st.HeaderText = "Статус"; st.ReadOnly = true;
            st.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            st.DefaultCellStyle.ForeColor = Theme.Dim;
            grid.Columns.Add(st);

            Panel wrap = new Panel();
            wrap.Dock = DockStyle.Fill; wrap.BackColor = Theme.Line; wrap.Padding = new Padding(1);
            wrap.Controls.Add(grid);

            p.Controls.Add(wrap);
            p.Controls.Add(bar);
            return p;
        }

        void GCol(string h, int w, bool ro)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.HeaderText = h; c.Width = w; c.ReadOnly = ro;
            if (ro) c.DefaultCellStyle.ForeColor = Theme.Dim;
            grid.Columns.Add(c);
        }

        // ================================================= page: calibration
        Panel PageCal()
        {
            Panel p = new Panel(); p.BackColor = Theme.Bg; p.AutoScroll = true;
            p.MouseEnter += delegate { try { p.Focus(); } catch { } };

            calBanner = new Banner();
            calBanner.Left = 0; calBanner.Top = 0; calBanner.Width = 900; calBanner.Height = 56;
            calBanner.Caption = "РЕЗУЛЬТАТ";
            calBanner.Text = "ще не запускалось";
            calBanner.Tint = Theme.Dim;
            p.Controls.Add(calBanner);

            Card c1 = new Card();
            c1.Left = 0; c1.Top = 68; c1.Width = 580; c1.Height = 252;
            c1.Title = "Кроки"; c1.Sub = "вимкнений крок просто пропускається";
            p.Controls.Add(c1);

            cLid = Ui.Chk(c1, "Lid calibration   —   кришка має бути ЗАКРИТА", 16, 56, 360);
            cSaveLid = Ui.Chk(c1, "після успіху зберегти: Save Lid data", 36, 80, 330);
            cSaveLid.ForeColor = Theme.Warn;
            Ui.Lab(c1, "таймаут, с", 400, 58, 70, true);
            nLidT = Ui.Num(c1, 474, 55, 90, 10, 900, 120);

            cShutter = Ui.Chk(c1, "ShutterCorrection   —   ручний шатер", 16, 116, 360);
            Ui.Lab(c1, "таймаут, с", 400, 118, 70, true);
            nShutT = Ui.Num(c1, 474, 115, 90, 5, 300, 30);

            cBg = Ui.Chk(c1, "BackgroundCorrection   —   корекція фону", 16, 148, 360);
            Ui.Lab(c1, "таймаут, с", 400, 150, 70, true);
            nBgT = Ui.Num(c1, 474, 147, 90, 5, 300, 30);

            Ui.Lab(c1, "Пауза між кроками, мс", 16, 190, 150, true);
            nPause = Ui.Num(c1, 172, 187, 95, 0, 20000, 800);
            cParamsFirst = Ui.Chk(c1, "спершу застосувати активний профіль параметрів", 16, 216, 400);
            cParamsFirst.ForeColor = Theme.Dim;

            Card c2 = new Card();
            c2.Left = 596; c2.Top = 68; c2.Width = 300; c2.Height = 252;
            c2.Title = "Порядок"; c2.Sub = "кроки виконуються згори вниз";
            p.Controls.Add(c2);

            lstOrder = new ListBox();
            lstOrder.Left = 14; lstOrder.Top = 56; lstOrder.Width = 196; lstOrder.Height = 92;
            lstOrder.BackColor = Theme.Field; lstOrder.ForeColor = Theme.Text;
            lstOrder.BorderStyle = BorderStyle.FixedSingle; lstOrder.Font = Theme.F;
            c2.Controls.Add(lstOrder);
            Ui.Btn(c2, "вгору", 216, 56, 70, BtnKind.Ghost, delegate { MoveOrder(-1); }).Height = 26;
            Ui.Btn(c2, "вниз", 216, 88, 70, BtnKind.Ghost, delegate { MoveOrder(1); }).Height = 26;
            Ui.Lab(c2, "Типово: lid → shutter → background", 14, 158, 270, true);
            Ui.Btn(c2, "скинути порядок", 14, 184, 150, BtnKind.Ghost, delegate
            {
                cfg.CalOrder = "lid,shutter,background"; FillOrder();
            }).Height = 26;

            bCal = Ui.Btn(p, "ЗАПУСТИТИ КАЛІБРУВАННЯ", 0, 336, 300, BtnKind.Primary, delegate { DoCalibration(); });
            bCal.Height = 46; bCal.Font = Theme.FBig;

            Label note = Ui.Lab(p, "", 320, 336, 580, true);
            note.Height = 50;
            note.Text = "Кінець операції визначається не таймером: Thermal Cam блокує групу кнопок, поки\r\n"
                      + "калібрується, і розблоковує, коли закінчив. Текст результату читається з накладки\r\n"
                      + "у вікні Thermal Cam і записується в журнал та у звіт CSV разом із серійником камери.";
            return p;
        }

        void FillOrder()
        {
            lstOrder.Items.Clear();
            string[] parts = cfg.CalOrder.Split(',');
            List<string> seen = new List<string>();
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim().ToLowerInvariant();
                if (Array.IndexOf(StepIds, t) < 0 || seen.Contains(t)) continue;
                seen.Add(t);
            }
            for (int i = 0; i < StepIds.Length; i++) if (!seen.Contains(StepIds[i])) seen.Add(StepIds[i]);
            for (int i = 0; i < seen.Count; i++) lstOrder.Items.Add(StepTitle(seen[i]));
            cfg.CalOrder = string.Join(",", seen.ToArray());
        }

        static string StepTitle(string id)
        {
            if (id == "lid") return "1. lid — Lid calibration";
            if (id == "shutter") return "2. shutter — Shutter";
            return "3. background — Background";
        }

        static string StepIdOf(string title)
        {
            for (int i = 0; i < StepIds.Length; i++)
                if (title.IndexOf(StepIds[i], StringComparison.OrdinalIgnoreCase) >= 0) return StepIds[i];
            return "";
        }

        void MoveOrder(int d)
        {
            int i = lstOrder.SelectedIndex;
            if (i < 0) return;
            int j = i + d;
            if (j < 0 || j >= lstOrder.Items.Count) return;
            object o = lstOrder.Items[i];
            lstOrder.Items.RemoveAt(i);
            lstOrder.Items.Insert(j, o);
            lstOrder.SelectedIndex = j;
            List<string> ids = new List<string>();
            for (int k = 0; k < lstOrder.Items.Count; k++) ids.Add(StepIdOf(lstOrder.Items[k].ToString()));
            cfg.CalOrder = string.Join(",", ids.ToArray());
        }

        // ================================================= page: flashing
        Panel PageFlash()
        {
            Panel p = new Panel(); p.BackColor = Theme.Bg; p.AutoScroll = true;
            p.MouseEnter += delegate { try { p.Focus(); } catch { } };

            flashBanner = new Banner();
            flashBanner.Left = 0; flashBanner.Top = 0; flashBanner.Width = 900; flashBanner.Height = 56;
            flashBanner.Caption = "СТАН";
            flashBanner.Text = "готово до роботи";
            flashBanner.Tint = Theme.Dim;
            p.Controls.Add(flashBanner);

            Card c1 = new Card();
            c1.Left = 0; c1.Top = 68; c1.Width = 900; c1.Height = 112;
            c1.Title = "Файл 1"; c1.Sub = "перший файл прошивки (Data update → Single file)";
            p.Controls.Add(c1);
            Ui.Lab(c1, "Тип файлу", 16, 56, 80, true);
            f1t = Ui.Box(c1, 100, 53, 200);
            Ui.Lab(c1, "Адреса в пристрої", 316, 56, 128, true);
            f1d = Ui.Box(c1, 448, 53, 200);
            Ui.Lab(c1, "Шлях", 16, 84, 80, true);
            f1p = Ui.Box(c1, 100, 81, 686);
            Ui.Btn(c1, "огляд", 796, 80, 86, BtnKind.Ghost, delegate { Browse(f1p); }).Height = 24;

            Card c2 = new Card();
            c2.Left = 0; c2.Top = 192; c2.Width = 900; c2.Height = 112;
            c2.Title = "Файл 2"; c2.Sub = "залиш порожнім, якщо треба прошити лише один файл";
            p.Controls.Add(c2);
            Ui.Lab(c2, "Тип файлу", 16, 56, 80, true);
            f2t = Ui.Box(c2, 100, 53, 200);
            Ui.Lab(c2, "Адреса в пристрої", 316, 56, 128, true);
            f2d = Ui.Box(c2, 448, 53, 200);
            Ui.Lab(c2, "Шлях", 16, 84, 80, true);
            f2p = Ui.Box(c2, 100, 81, 686);
            Ui.Btn(c2, "огляд", 796, 80, 86, BtnKind.Ghost, delegate { Browse(f2p); }).Height = 24;

            Card c3 = new Card();
            c3.Left = 0; c3.Top = 316; c3.Width = 900; c3.Height = 196;
            c3.Title = "Перепідключення камери між файлами";
            c3.Sub = "файл 1 → USB off → Reload → USB on → Reload → Connect → файл 2";
            p.Controls.Add(c3);

            Ui.Lab(c3, "Фільтр USB", 16, 58, 80, true);
            txtUsb = Ui.Box(c3, 100, 55, 200);
            Ui.Lab(c3, "Кнопка Reload", 316, 58, 90, true);
            cbReload = Ui.Combo(c3, 410, 55, 180, false);
            Ui.Lab(c3, "Кнопка Connect", 606, 58, 100, true);
            cbConnect = Ui.Combo(c3, 710, 55, 172, false);

            Ui.Lab(c3, "пауза після USB off, мс", 16, 92, 150, true);
            nOff = Ui.Num(c3, 170, 89, 92, 0, 120000, 1500);
            Ui.Lab(c3, "після Reload, мс", 272, 92, 112, true);
            nAfterRel = Ui.Num(c3, 386, 89, 92, 0, 120000, 2000);
            Ui.Lab(c3, "після USB on, мс", 488, 92, 112, true);
            nOn = Ui.Num(c3, 602, 89, 92, 0, 240000, 4000);
            Ui.Lab(c3, "після Connect, мс", 704, 92, 110, true);
            nAfterCon = Ui.Num(c3, 816, 89, 68, 0, 240000, 6000);
            Ui.Lab(c3, "таймаут на один файл, с", 16, 124, 150, true);
            nFlashT = Ui.Num(c3, 174, 121, 100, 20, 7200, 300);
            chkAutoOk = Ui.Chk(c3, "самому закривати діалоги (OK)", 278, 122, 230);
            chkCalAfter = Ui.Chk(c3, "після прошивки одразу калібрувати", 510, 122, 250);
            chkCalAfter.ForeColor = Theme.Warn;

            Label adm = Ui.Lab(c3, "", 16, 156, 860, true);
            adm.Text = Usb.IsAdmin()
                ? "Права адміністратора є — USB перемикатиметься автоматично."
                : "Прав адміністратора немає: USB автоматично не перемкнеться. Перезапусти від імені адміністратора або перетикай камеру вручну за підказками у журналі.";
            adm.ForeColor = Usb.IsAdmin() ? Theme.Ok : Theme.Warn;

            bFlash = Ui.Btn(p, "ПРОШИТИ", 0, 528, 220, BtnKind.Danger, delegate { DoFlash(); });
            bFlash.Height = 46; bFlash.Font = Theme.FBig;
            bUsbTest = Ui.Btn(p, "Тест USB off → on", 236, 528, 170, BtnKind.Normal, delegate { DoUsbTest(); });
            bUsbTest.Height = 46;

            flashBar = new ProgressBar();
            flashBar.Left = 420; flashBar.Top = 540; flashBar.Width = 480; flashBar.Height = 22;
            flashBar.Minimum = 0; flashBar.Maximum = 100;
            p.Controls.Add(flashBar);
            return p;
        }

        void Browse(TextBox t)
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Filter = "Файли прошивки (*.bin)|*.bin|Усі файли (*.*)|*.*";
            try
            {
                if (t.Text.Trim().Length > 0)
                {
                    string dd = Path.GetDirectoryName(t.Text.Replace('/', '\\'));
                    if (Directory.Exists(dd)) d.InitialDirectory = dd;
                }
            }
            catch { }
            if (d.ShowDialog(this) == DialogResult.OK) t.Text = d.FileName;
        }

        // ================================================= page: settings
        static string[] KeyNames()
        {
            List<string> l = new List<string>();
            l.Add("—");
            for (int i = 1; i <= 12; i++) l.Add("F" + i);
            return l.ToArray();
        }

        public static uint KeyVk(string name)
        {
            if (name == null) return 0;
            name = name.Trim().ToUpperInvariant();
            if (!name.StartsWith("F")) return 0;
            int n;
            if (!int.TryParse(name.Substring(1), out n)) return 0;
            if (n < 1 || n > 12) return 0;
            return (uint)(0x70 + n - 1);
        }

        Panel PageSettings()
        {
            Panel p = new Panel(); p.BackColor = Theme.Bg; p.AutoScroll = true;
            p.MouseEnter += delegate { try { p.Focus(); } catch { } };

            Card c1 = new Card();
            c1.Left = 0; c1.Top = 0; c1.Width = 900; c1.Height = 156;
            c1.Title = "Підключення"; c1.Sub = "як програма знаходить вікно Thermal Cam і як швидко діє";
            p.Controls.Add(c1);
            Ui.Lab(c1, "Назва вікна містить", 16, 58, 130, true);
            sWin = Ui.Box(c1, 150, 55, 220);
            Ui.Lab(c1, "Пауза між діями, мс", 392, 58, 128, true);
            sStep = Ui.Num(c1, 522, 55, 100, 30, 5000, 150);
            Ui.Lab(c1, "Пауза після зміни сторінки, мс", 634, 58, 180, true);
            sPage = Ui.Num(c1, 782, 55, 100, 50, 10000, 500);
            sClick = Ui.Chk(c1, "дозволити клік мишею, коли UI Automation не спрацювала", 16, 88, 430);
            sAuto = Ui.Chk(c1, "підключатись автоматично при запуску", 16, 112, 330);
            Ui.Btn(c1, "Діагностика вікон", 596, 110, 150, BtnKind.Ghost, delegate { DoDiagnose(); }).Height = 26;
            Ui.Btn(c1, "Підключитись", 756, 110, 126, BtnKind.Normal, delegate { DoAttach(false); }).Height = 26;

            Card c2 = new Card();
            c2.Left = 0; c2.Top = 168; c2.Width = 440; c2.Height = 186;
            c2.Title = "Гарячі клавіші"; c2.Sub = "працюють, навіть коли вікно ThermalFill згорнуте";
            p.Controls.Add(c2);
            sHk = Ui.Chk(c2, "увімкнути гарячі клавіші", 16, 54, 260);
            Ui.Lab(c2, "Застосувати параметри", 16, 88, 180, true);
            sHkApply = Ui.Combo(c2, 300, 85, 120, true);
            Ui.Lab(c2, "Калібрування", 16, 118, 180, true);
            sHkCal = Ui.Combo(c2, 300, 115, 120, true);
            Ui.Lab(c2, "Зупинити операцію", 16, 148, 180, true);
            sHkStop = Ui.Combo(c2, 300, 145, 120, true);
            sHkApply.Items.AddRange(KeyNames());
            sHkCal.Items.AddRange(KeyNames());
            sHkStop.Items.AddRange(KeyNames());

            Card c3 = new Card();
            c3.Left = 456; c3.Top = 168; c3.Width = 444; c3.Height = 186;
            c3.Title = "Розпізнавання результату";
            c3.Sub = "слова через ; — за ними читається напис у вікні Thermal Cam";
            p.Controls.Add(c3);
            Ui.Lab(c3, "успіх", 16, 58, 56, true);
            sOk = Ui.Box(c3, 76, 55, 350);
            sOk.ForeColor = Theme.Ok;
            Ui.Lab(c3, "помилка", 16, 86, 56, true);
            sFail = Ui.Box(c3, 76, 83, 350);
            sFail.ForeColor = Theme.Fail;
            Ui.Lab(c3, "Приклади: «Lid calibration success», «Palette color read failed!»", 16, 114, 420, true);
            Ui.Lab(c3, "Регістр не має значення. Збіг з «помилка» має пріоритет.", 16, 132, 420, true);

            Card c4 = new Card();
            c4.Left = 0; c4.Top = 366; c4.Width = 440; c4.Height = 200;
            c4.Title = "Журнал і звіти";
            c4.Sub = "усе зберігається поруч із ThermalFill.exe";
            p.Controls.Add(c4);
            sLogFile = Ui.Chk(c4, "писати журнал у ThermalFill-log.txt", 16, 54, 400);
            sCsv = Ui.Chk(c4, "вести звіт по камерах у CSV", 16, 80, 400);
            sShowLog = Ui.Chk(c4, "показувати журнал унизу вікна", 16, 106, 400);
            sDark = Ui.Chk(c4, "темна тема (після перезапуску)", 16, 132, 400);
            Ui.Lab(c4, "рядків у вікні журналу", 16, 164, 150, true);
            sKeep = Ui.Num(c4, 172, 161, 104, 200, 100000, 2000);

            Card c5 = new Card();
            c5.Left = 456; c5.Top = 366; c5.Width = 444; c5.Height = 200;
            c5.Title = "Оновлення";
            c5.Sub = "нові версії беруться з релізів GitHub";
            p.Controls.Add(c5);
            Ui.Lab(c5, "Версія", 16, 56, 56, true);
            Label ver = Ui.Lab(c5, Version, 74, 56, 80, false);
            ver.Font = Theme.FBold;
            Ui.Lab(c5, "Репозиторій", 16, 84, 90, true);
            sRepo = Ui.Box(c5, 112, 81, 314);
            sUpd = Ui.Chk(c5, "перевіряти оновлення при запуску", 16, 110, 300);
            Ui.Btn(c5, "Перевірити зараз", 16, 140, 150, BtnKind.Normal, delegate
            {
                PullUiToCfg();
                CheckUpdate(true);
            }).Height = 26;
            Ui.Btn(c5, "Сторінка проєкту", 174, 140, 150, BtnKind.Ghost, delegate
            {
                PullUiToCfg();
                try { Process.Start(new ProcessStartInfo("https://github.com/" + cfg.UpdRepo) { UseShellExecute = true }); }
                catch (Exception ex) { Info("не вдалося відкрити: " + ex.Message, 2); }
            }).Height = 26;
            Ui.Lab(c5, "Новий .exe заміняє цей файл, налаштування й профілі лишаються.", 16, 172, 410, true);

            Ui.Btn(p, "ЗБЕРЕГТИ НАЛАШТУВАННЯ", 0, 580, 240, BtnKind.Primary, delegate
            {
                SaveAll();
                Info("налаштування збережено у ThermalFill.ini", 1);
            }).Height = 40;
            Ui.Btn(p, "Скинути до типових", 256, 580, 170, BtnKind.Ghost, delegate
            {
                if (MessageBox.Show(this, "Скинути всі налаштування до типових? Профілі параметрів залишаться.",
                    "ThermalFill", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Cfg d = new Cfg();
                d.ActiveProfile = cfg.ActiveProfile;
                cfg = d; eng.C = cfg;
                PushCfgToUi();
                Info("налаштування скинуто", 3);
            }).Height = 40;
            Ui.Btn(p, "Відкрити папку", 438, 580, 150, BtnKind.Ghost, delegate { Open(dir); }).Height = 40;
            Ui.Btn(p, "ThermalFill.ini", 598, 580, 150, BtnKind.Ghost, delegate { SaveAll(); Open(iniPath); }).Height = 40;

            return p;
        }

        // ================================================= cfg <-> ui
        bool pushing = false;

        void PushCfgToUi()
        {
            pushing = true;
            chkAllow.Checked = cfg.AllowWrite;

            sWin.Text = cfg.WinTitle;
            sStep.Value = Clamp(cfg.StepDelay, 30, 5000);
            sPage.Value = Clamp(cfg.PageDelay, 50, 10000);
            sClick.Checked = cfg.ClickFallback;
            sAuto.Checked = cfg.AutoAttach;

            sHk.Checked = cfg.HkEnabled;
            sHkApply.SelectedItem = Pick(sHkApply, cfg.HkApply);
            sHkCal.SelectedItem = Pick(sHkCal, cfg.HkCal);
            sHkStop.SelectedItem = Pick(sHkStop, cfg.HkStop);

            sOk.Text = cfg.OkWords;
            sFail.Text = cfg.FailWords;

            sLogFile.Checked = cfg.LogToFile;
            sCsv.Checked = cfg.LogCsv;
            sShowLog.Checked = cfg.ShowLog;
            sDark.Checked = cfg.DarkTheme;
            sKeep.Value = Clamp(cfg.LogKeep, 200, 100000);
            sRepo.Text = cfg.UpdRepo;
            sUpd.Checked = cfg.UpdCheck;

            cLid.Checked = cfg.CalLid; cSaveLid.Checked = cfg.CalSaveLid;
            cShutter.Checked = cfg.CalShutter; cBg.Checked = cfg.CalBg;
            cParamsFirst.Checked = cfg.CalApplyParamsFirst;
            nLidT.Value = Clamp(cfg.CalLidTimeout, 10, 900);
            nShutT.Value = Clamp(cfg.CalShutterTimeout, 5, 300);
            nBgT.Value = Clamp(cfg.CalBgTimeout, 5, 300);
            nPause.Value = Clamp(cfg.CalPause, 0, 20000);
            FillOrder();

            f1t.Text = cfg.F1Type; f1d.Text = cfg.F1Dev; f1p.Text = cfg.F1Path;
            f2t.Text = cfg.F2Type; f2d.Text = cfg.F2Dev; f2p.Text = cfg.F2Path;
            txtUsb.Text = cfg.UsbFilter;
            cbReload.Text = cfg.BtnReload; cbConnect.Text = cfg.BtnConnect;
            nOff.Value = Clamp(cfg.DelUsbOff, 0, 120000);
            nAfterRel.Value = Clamp(cfg.DelAfterReload, 0, 120000);
            nOn.Value = Clamp(cfg.DelUsbOn, 0, 240000);
            nAfterCon.Value = Clamp(cfg.DelAfterConnect, 0, 240000);
            nFlashT.Value = Clamp(cfg.FlashTimeout, 20, 7200);
            chkAutoOk.Checked = cfg.AutoOk;
            chkCalAfter.Checked = cfg.FlashThenCal;

            logPanel.Visible = cfg.ShowLog;
            pushing = false;
        }

        static object Pick(ComboBox c, string v)
        {
            for (int i = 0; i < c.Items.Count; i++)
                if (string.Equals(c.Items[i].ToString(), v, StringComparison.OrdinalIgnoreCase)) return c.Items[i];
            return c.Items.Count > 0 ? c.Items[0] : null;
        }

        static decimal Clamp(int v, int mn, int mx) { return (decimal)Math.Max(mn, Math.Min(mx, v)); }

        void PullUiToCfg()
        {
            if (pushing) return;
            cfg.AllowWrite = chkAllow.Checked;

            cfg.WinTitle = sWin.Text.Trim().Length == 0 ? "Thermal Cam" : sWin.Text.Trim();
            cfg.StepDelay = (int)sStep.Value;
            cfg.PageDelay = (int)sPage.Value;
            cfg.ClickFallback = sClick.Checked;
            cfg.AutoAttach = sAuto.Checked;

            cfg.HkEnabled = sHk.Checked;
            cfg.HkApply = sHkApply.Text;
            cfg.HkCal = sHkCal.Text;
            cfg.HkStop = sHkStop.Text;

            cfg.OkWords = sOk.Text;
            cfg.FailWords = sFail.Text;

            cfg.LogToFile = sLogFile.Checked;
            cfg.LogCsv = sCsv.Checked;
            cfg.ShowLog = sShowLog.Checked;
            cfg.DarkTheme = sDark.Checked;
            cfg.LogKeep = (int)sKeep.Value;
            cfg.UpdRepo = sRepo.Text.Trim();
            cfg.UpdCheck = sUpd.Checked;

            cfg.CalLid = cLid.Checked; cfg.CalSaveLid = cSaveLid.Checked;
            cfg.CalShutter = cShutter.Checked; cfg.CalBg = cBg.Checked;
            cfg.CalApplyParamsFirst = cParamsFirst.Checked;
            cfg.CalLidTimeout = (int)nLidT.Value;
            cfg.CalShutterTimeout = (int)nShutT.Value;
            cfg.CalBgTimeout = (int)nBgT.Value;
            cfg.CalPause = (int)nPause.Value;

            cfg.F1Type = f1t.Text.Trim(); cfg.F1Dev = f1d.Text.Trim(); cfg.F1Path = f1p.Text.Trim();
            cfg.F2Type = f2t.Text.Trim(); cfg.F2Dev = f2d.Text.Trim(); cfg.F2Path = f2p.Text.Trim();
            cfg.UsbFilter = txtUsb.Text.Trim();
            cfg.BtnReload = cbReload.Text.Trim(); cfg.BtnConnect = cbConnect.Text.Trim();
            cfg.DelUsbOff = (int)nOff.Value;
            cfg.DelAfterReload = (int)nAfterRel.Value;
            cfg.DelUsbOn = (int)nOn.Value;
            cfg.DelAfterConnect = (int)nAfterCon.Value;
            cfg.FlashTimeout = (int)nFlashT.Value;
            cfg.AutoOk = chkAutoOk.Checked;
            cfg.FlashThenCal = chkCalAfter.Checked;

            if (cmbProfile.Text.Length > 0) cfg.ActiveProfile = cmbProfile.Text;

            logPanel.Visible = cfg.ShowLog;
            eng.C = cfg;
        }

        void SaveAll()
        {
            PullUiToCfg();
            cfg.Save(ini);
            try { ini.Save(iniPath); } catch (Exception ex) { Info("запис ThermalFill.ini: " + ex.Message, 2); }
            RefreshHotkeys();
        }

        // ================================================= grid / profiles
        string Cell(int r, int c)
        {
            object o = grid.Rows[r].Cells[c].Value;
            return o == null ? "" : o.ToString();
        }

        bool Picked(int r) { return Cell(r, 0) == "True"; }

        void SetAll(bool on)
        {
            for (int i = 0; i < grid.Rows.Count; i++)
                if (grid.Rows[i].Visible) grid.Rows[i].Cells[0].Value = on;
        }

        void CopyCurrentIntoValues()
        {
            int n = 0;
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                if (!Picked(i)) continue;
                grid.Rows[i].Cells[5].Value = Cell(i, 6);
                n++;
            }
            Info("підставлено поточні значення у " + n + " вибраних полів", 1);
        }

        void Refilter()
        {
            string f = txtFilter.Text.Trim().ToLowerInvariant();
            bool only = chkOnlyPicked.Checked;
            try { grid.CurrentCell = null; } catch { }
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                bool vis = true;
                if (only && !Picked(i)) vis = false;
                if (vis && f.Length > 0)
                {
                    string hay = (Cell(i, 1) + " " + Cell(i, 2) + " " + Cell(i, 3) + " " + Cell(i, 4)).ToLowerInvariant();
                    vis = hay.Contains(f);
                }
                grid.Rows[i].Visible = vis;
            }
        }

        void LoadScanCache()
        {
            grid.Rows.Clear();
            Ini sc = Ini.Load(scanPath);
            if (!sc.Has("Fields")) return;
            List<string[]> f = sc.Section("Fields");
            for (int i = 0; i < f.Count; i++)
            {
                string[] k = f[i][0].Split('|');
                if (k.Length < 3) continue;
                string[] v = f[i][1].Split('|');
                AddRow(k[0], k[1], k[2],
                       v.Length > 0 ? v[0] : Engine.KindOf(k[2]),
                       "", v.Length > 1 ? v[1] : "",
                       (v.Length > 2 && v[2] == "0") ? "заблоковано" : "");
            }
            if (grid.Rows.Count > 0) Info("список полів завантажено: " + grid.Rows.Count, 0);
        }

        int AddRow(string page, string tab, string id, string kind, string val, string now, string status)
        {
            int r = grid.Rows.Add();
            grid.Rows[r].Cells[0].Value = false;
            grid.Rows[r].Cells[1].Value = page;
            grid.Rows[r].Cells[2].Value = tab;
            grid.Rows[r].Cells[3].Value = id;
            grid.Rows[r].Cells[4].Value = kind;
            grid.Rows[r].Cells[5].Value = val;
            grid.Rows[r].Cells[6].Value = now;
            grid.Rows[r].Cells[7].Value = status;
            return r;
        }

        void SaveScanCache(List<Node> nodes)
        {
            Ini sc = new Ini();
            for (int i = 0; i < nodes.Count; i++)
            {
                Node n = nodes[i];
                sc.Add("Fields", n.Key, n.Kind + "|" + (n.Value ?? "").Replace("|", "/") + "|" + (n.Enabled ? "1" : "0"));
            }
            try { sc.Save(scanPath); } catch (Exception ex) { Info("запис списку полів: " + ex.Message, 2); }
        }

        void FillGrid(List<Node> nodes)
        {
            Dictionary<string, string[]> keep = new Dictionary<string, string[]>();
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                string key = Cell(i, 1) + "|" + Cell(i, 2) + "|" + Cell(i, 3);
                if (Picked(i) || Cell(i, 5).Length > 0)
                    keep[key] = new string[] { Picked(i) ? "1" : "0", Cell(i, 5) };
            }
            grid.Rows.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                Node n = nodes[i];
                string val = ""; bool ap = false;
                if (keep.ContainsKey(n.Key)) { ap = keep[n.Key][0] == "1"; val = keep[n.Key][1]; }
                int r = AddRow(n.Page, n.Tab, n.Id, n.Kind, val, n.Value, n.Enabled ? "" : "заблоковано");
                grid.Rows[r].Cells[0].Value = ap;
            }
            Refilter();
        }

        void LoadProfiles()
        {
            cmbProfile.Items.Clear();
            for (int i = 0; i < ini.Sections.Count; i++)
            {
                string s = ini.Sections[i];
                if (s.StartsWith("Profile:", StringComparison.OrdinalIgnoreCase))
                    cmbProfile.Items.Add(s.Substring(8));
            }
            if (cmbProfile.Items.Count == 0) { ini.Section("Profile:default"); cmbProfile.Items.Add("default"); }
            int idx = cmbProfile.Items.IndexOf(cfg.ActiveProfile);
            cmbProfile.SelectedIndex = idx >= 0 ? idx : 0;
        }

        void ApplyProfile(string prof)
        {
            if (prof == null || prof.Length == 0) return;
            string sec = "Profile:" + prof;
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                grid.Rows[i].Cells[0].Value = false;
                grid.Rows[i].Cells[5].Value = "";
            }
            if (!ini.Has(sec)) { Refilter(); return; }
            List<string[]> f = ini.Section(sec);
            int found = 0;
            for (int i = 0; i < f.Count; i++)
            {
                string key = f[i][0], val = f[i][1];
                bool hit = false;
                for (int r = 0; r < grid.Rows.Count; r++)
                {
                    if (Cell(r, 1) + "|" + Cell(r, 2) + "|" + Cell(r, 3) != key) continue;
                    grid.Rows[r].Cells[0].Value = true;
                    grid.Rows[r].Cells[5].Value = val;
                    hit = true; found++; break;
                }
                if (!hit)
                {
                    string[] k = key.Split('|');
                    if (k.Length < 3) continue;
                    int r = AddRow(k[0], k[1], k[2], Engine.KindOf(k[2]), val, "", "не було сканування");
                    grid.Rows[r].Cells[0].Value = true;
                }
            }
            Refilter();
            Info("профіль '" + prof + "': " + f.Count + " полів (" + found + " знайдено у списку)", 0);
        }

        void SaveProfile()
        {
            string prof = cmbProfile.Text;
            if (prof.Length == 0) { Info("спочатку створи профіль", 3); return; }
            string sec = "Profile:" + prof;
            ini.Remove(sec);
            int n = 0;
            for (int r = 0; r < grid.Rows.Count; r++)
            {
                if (!Picked(r)) continue;
                ini.Add(sec, Cell(r, 1) + "|" + Cell(r, 2) + "|" + Cell(r, 3), Cell(r, 5));
                n++;
            }
            if (n == 0) ini.Section(sec);
            SaveAll();
            Info("профіль '" + prof + "' збережено: " + n + " полів", 1);
        }

        void NewProfile(bool copy)
        {
            string name = Prompt(copy ? "Назва копії профілю:" : "Назва нового профілю:",
                                 copy ? cmbProfile.Text + "-копія" : "профіль" + (cmbProfile.Items.Count + 1));
            if (name == null) return;
            name = name.Trim().Replace("[", "").Replace("]", "").Replace("=", "").Replace("|", "");
            if (name.Length == 0) return;
            if (cmbProfile.Items.IndexOf(name) >= 0) { Info("такий профіль уже є", 3); return; }
            if (!copy)
                for (int i = 0; i < grid.Rows.Count; i++)
                { grid.Rows[i].Cells[0].Value = false; grid.Rows[i].Cells[5].Value = ""; }
            ini.Section("Profile:" + name);
            cmbProfile.Items.Add(name);
            cfg.ActiveProfile = name;
            cmbProfile.SelectedIndex = cmbProfile.Items.IndexOf(name);
            SaveProfile();
        }

        void DelProfile()
        {
            string prof = cmbProfile.Text;
            if (prof.Length == 0) return;
            if (MessageBox.Show(this, "Видалити профіль '" + prof + "'?", "ThermalFill",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            ini.Remove("Profile:" + prof);
            cmbProfile.Items.Remove(prof);
            if (cmbProfile.Items.Count == 0) { ini.Section("Profile:default"); cmbProfile.Items.Add("default"); }
            cmbProfile.SelectedIndex = 0;
            SaveAll();
            Info("профіль видалено", 3);
        }

        string Prompt(string text, string def)
        {
            Form f = new Form();
            f.Text = "ThermalFill"; f.ClientSize = new Size(400, 126);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false;
            f.BackColor = Theme.Panel; f.ForeColor = Theme.Text; f.Font = Theme.F;
            Ui.Lab(f, text, 16, 16, 360, false);
            TextBox t = Ui.Box(f, 16, 40, 368);
            t.Text = def; t.SelectAll();
            TfButton ok = Ui.Btn(f, "OK", 200, 80, 88, BtnKind.Primary, null);
            TfButton no = Ui.Btn(f, "Скасувати", 296, 80, 88, BtnKind.Ghost, null);
            ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
            no.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            f.AcceptButton = null;
            t.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { f.DialogResult = DialogResult.OK; f.Close(); }
                if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); }
            };
            return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
        }

        // ================================================= worker
        void Run(string name, ThreadStart work)
        {
            if (busy) { Info("зайнято — «" + name + "» пропущено", 3); return; }
            busy = true;
            eng.Cancel = false;
            SetBusy(true);
            Thread t = new Thread(delegate()
            {
                try { work(); }
                catch (Exception ex) { Info("ПОМИЛКА [" + name + "]: " + ex.Message, 2); }
                finally
                {
                    busy = false;
                    try { BeginInvoke(new MethodInvoker(delegate { SetBusy(false); })); } catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void SetBusy(bool on)
        {
            bScan.Enabled = !on; bRead.Enabled = !on; bApply.Enabled = !on;
            bCal.Enabled = !on; bFlash.Enabled = !on; bUsbTest.Enabled = !on;
            btnAttachRail.Enabled = !on;
            btnStop.Enabled = on;
            Cursor = on ? Cursors.AppStarting : Cursors.Default;
        }

        void Ui2(MethodInvoker m)
        {
            try { if (IsHandleCreated) BeginInvoke(m); } catch { }
        }

        void RailStatus(bool ok, string model, string sn)
        {
            Ui2(delegate
            {
                lblConn.Text = ok ? "● підключено" : "● не підключено";
                lblConn.ForeColor = ok ? Theme.Ok : Theme.Fail;
                lblModel.Text = "модель: " + (model.Length > 0 ? model : "—");
                lblSn.Text = "S/N: " + (sn.Length > 0 ? sn : "—");
                lblAdminRail.Text = Usb.IsAdmin() ? "" : "без прав адміністратора";
            });
        }

        void PollStatus()
        {
            if (busy) return;
            Thread t = new Thread(delegate()
            {
                bool ok = false;
                try { ok = eng.Verify(); } catch { }
                if (!ok)
                {
                    try { ok = eng.Attach(false); } catch { }
                }
                string m = ok ? eng.ProductType() : "";
                if (ok && m.Length > 0) lastProduct = m;
                RailStatus(ok, ok ? lastProduct : "", lastSerial);
            });
            t.IsBackground = true;
            t.Start();
        }

        // ================================================= operations
        void DoAttach(bool silent)
        {
            PullUiToCfg();
            Run("підключення", delegate
            {
                if (!eng.Attach(true)) { RailStatus(false, "", ""); return; }
                lastProduct = eng.ProductType();
                lastSerial = Usb.Serial(cfg.UsbFilter);
                string page = eng.CurrentPage();
                Info("модель: " + (lastProduct.Length > 0 ? lastProduct : "?")
                     + "   S/N: " + (lastSerial.Length > 0 ? lastSerial : "?")
                     + "   сторінка: " + (page.Length > 0 ? page : "?"), 1);
                RailStatus(true, lastProduct, lastSerial);
                List<string> names = eng.AllButtonNames();
                Ui2(delegate
                {
                    string r = cbReload.Text, c = cbConnect.Text;
                    cbReload.Items.Clear(); cbConnect.Items.Clear();
                    for (int i = 0; i < names.Count; i++) { cbReload.Items.Add(names[i]); cbConnect.Items.Add(names[i]); }
                    cbReload.Text = r; cbConnect.Text = c;
                    if (r.Length == 0 || cbReload.Items.IndexOf(r) < 0) GuessButton(cbReload, names, "reload");
                    if (c.Length == 0 || cbConnect.Items.IndexOf(c) < 0) GuessButton(cbConnect, names, "connect");
                });
                if (cfg.UpdCheck) CheckUpdate(false);
            });
        }

        static void GuessButton(ComboBox box, List<string> names, string want)
        {
            for (int i = 0; i < names.Count; i++)
                if (names[i].IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) { box.Text = names[i]; return; }
        }

        void DoDiagnose()
        {
            PullUiToCfg();
            Run("діагностика", delegate { eng.Diagnose(); });
        }

        void DoScan()
        {
            PullUiToCfg();
            Run("сканування", delegate
            {
                if (!eng.Ready()) return;
                List<Node> nodes = eng.Scan();
                if (nodes.Count == 0) { Info("нічого не знайдено", 3); return; }
                SaveScanCache(nodes);
                Ui2(delegate { FillGrid(nodes); });
            });
        }

        void DoRead()
        {
            PullUiToCfg();
            Run("читання значень", delegate
            {
                if (!eng.Ready()) return;
                List<Node> nodes = eng.Scan();
                Ui2(delegate
                {
                    for (int i = 0; i < nodes.Count; i++)
                        for (int r = 0; r < grid.Rows.Count; r++)
                        {
                            if (Cell(r, 1) + "|" + Cell(r, 2) + "|" + Cell(r, 3) != nodes[i].Key) continue;
                            grid.Rows[r].Cells[6].Value = nodes[i].Value;
                            grid.Rows[r].Cells[7].Value = nodes[i].Enabled ? "" : "заблоковано";
                            break;
                        }
                    Info("поточні значення оновлено", 1);
                });
            });
        }

        List<RowSpec> PickedRows()
        {
            List<RowSpec> specs = new List<RowSpec>();
            for (int r = 0; r < grid.Rows.Count; r++)
            {
                if (!Picked(r)) continue;
                RowSpec s = new RowSpec();
                s.Row = r;
                s.Page = Cell(r, 1); s.Tab = Cell(r, 2); s.Id = Cell(r, 3);
                s.Kind = Cell(r, 4); s.Value = Cell(r, 5);
                if (s.Kind.Length == 0) s.Kind = Engine.KindOf(s.Id);
                specs.Add(s);
            }
            specs.Sort(delegate(RowSpec a, RowSpec b)
            {
                int c = string.Compare(a.Page, b.Page, StringComparison.Ordinal);
                return c != 0 ? c : string.Compare(a.Tab, b.Tab, StringComparison.Ordinal);
            });
            return specs;
        }

        void DoApply()
        {
            PullUiToCfg();
            List<RowSpec> specs = PickedRows();
            if (specs.Count == 0) { Info("жодне поле не позначене — нічого не змінюю", 3); return; }
            Run("застосування параметрів", delegate { ApplyCore(specs); });
        }

        bool ApplyCore(List<RowSpec> specs)
        {
            if (!eng.Ready()) return false;
            eng.Focus();
            Thread.Sleep(250);
            int ok = 0, bad = 0;
            Info("── застосовую " + specs.Count + " полів, профіль '" + cfg.ActiveProfile + "' ──", 0);
            for (int i = 0; i < specs.Count; i++)
            {
                if (eng.Cancel) { Info("зупинено користувачем", 3); break; }
                RowSpec s = specs[i];
                string err;
                if (!eng.GoPage(s.Page)) err = "сторінка недоступна";
                else if (!eng.GoTab(s.Tab)) err = "вкладка недоступна";
                else
                {
                    object el = eng.FindByLeaf(s.Id);
                    err = el == null ? "поле не знайдено" : eng.SetByKind(el, s.Kind, s.Value);
                }
                if (err.Length == 0)
                {
                    ok++;
                    Info("  OK   " + s.Id + " = " + s.Value, 1);
                    SetCell(s.Row, 7, "записано " + DateTime.Now.ToString("HH:mm:ss"));
                }
                else
                {
                    bad++;
                    Info("  --   " + s.Id + " = " + s.Value + "   → " + err, 2);
                    SetCell(s.Row, 7, err);
                }
            }
            Info("── готово: " + ok + " записано, " + bad + " з помилкою ──", bad == 0 ? 1 : 3);
            Csv("apply-params", ok + " ok / " + bad + " err");
            return bad == 0;
        }

        void SetCell(int r, int c, string v)
        {
            Ui2(delegate { if (r < grid.Rows.Count) grid.Rows[r].Cells[c].Value = v; });
        }

        void CalBan(string text, Color tint)
        {
            Ui2(delegate { calBanner.Text = text; calBanner.Tint = tint; calBanner.Invalidate(); });
        }

        void FlashBan(string text, Color tint)
        {
            Ui2(delegate { flashBanner.Text = text; flashBanner.Tint = tint; flashBanner.Invalidate(); });
        }

        void Bar(int v)
        {
            Ui2(delegate { flashBar.Value = Math.Max(0, Math.Min(100, v)); });
        }

        void DoCalibration()
        {
            PullUiToCfg();
            if (!cfg.CalLid && !cfg.CalShutter && !cfg.CalBg) { Info("жодного кроку калібрування не вибрано", 3); return; }
            List<RowSpec> pre = cfg.CalApplyParamsFirst ? PickedRows() : new List<RowSpec>();
            Run("калібрування", delegate { CalCore(pre); });
        }

        void CalCore(List<RowSpec> pre)
        {
            if (!eng.Ready()) { CalBan("немає зв'язку з Thermal Cam", Theme.Fail); return; }
            eng.Focus();
            Thread.Sleep(250);
            lastProduct = eng.ProductType();
            if (lastSerial.Length == 0) lastSerial = Usb.Serial(cfg.UsbFilter);
            CalBan("виконується…", Theme.Accent);
            if (pre.Count > 0) ApplyCore(pre);

            List<string> summary = new List<string>();
            string[] order = cfg.CalOrder.Split(',');
            for (int i = 0; i < order.Length; i++)
            {
                if (eng.Cancel) { Info("зупинено користувачем", 3); break; }
                string id = order[i].Trim().ToLowerInvariant();
                if (id == "lid" && cfg.CalLid) summary.Add("lid=" + StepLid());
                else if (id == "shutter" && cfg.CalShutter) summary.Add("shutter=" + StepSimple(
                    "ShutterCorrection", "pushButton_ManualFfc", cfg.CalShutterTimeout * 1000, "shutter"));
                else if (id == "background" && cfg.CalBg) summary.Add("background=" + StepSimple(
                    "BackgroundCorrection", "pushButton_HitBackground", cfg.CalBgTimeout * 1000, "background"));
                else continue;
                if (cfg.CalPause > 0) Thread.Sleep(cfg.CalPause);
            }

            string all = string.Join("    ", summary.ToArray());
            bool bad = all.IndexOf("FAIL") >= 0 || all.IndexOf("?") >= 0;
            CalBan(all.Length > 0 ? all : "нічого не виконано", all.Length == 0 ? Theme.Dim : (bad ? Theme.Fail : Theme.Ok));
            Info("── калібрування завершено: " + all + " ──", bad ? 3 : 1);
        }

        string StepLid()
        {
            Info("── Lid calibration ──", 0);
            if (!eng.GoPage("System function") || !eng.GoTab("Calibration setting"))
            { Info("не вдалося відкрити Calibration setting", 2); return "?"; }

            object r = eng.FindByLeaf("radioButton_LidCalibration");
            if (r != null) eng.SetByKind(r, "radio", "1");
            Thread.Sleep(500);

            object b = eng.FindByLeaf("pushButton_LidCaliButton");
            if (b == null || !Engine.En(b)) { Info("кнопка 'Lid calibration' недоступна", 2); return "?"; }
            eng.Act(b);
            Info("натиснуто 'Lid calibration', чекаю…", 0);

            bool wb;
            string msg = eng.Wait("widget_LidGroup", 10000, cfg.CalLidTimeout * 1000, out wb);
            string v = Verdict("Lid calibration", msg, wb);
            Csv("lid-calibration", msg.Length > 0 ? msg : v);

            if (v == "OK" && cfg.CalSaveLid)
            {
                if (!cfg.AllowWrite) { Info("Save Lid data пропущено: немає галочки «дозволити запис у камеру»", 3); return v; }
                Thread.Sleep(600);
                if (!eng.InvokeByLeaf("pushButton_LidDateSave")) return v;
                bool wb2;
                string m2 = eng.Wait("widget_LidGroup", 6000, 60000, out wb2);
                string v2 = Verdict("Save Lid data", m2, wb2);
                Csv("save-lid-data", m2.Length > 0 ? m2 : v2);
                return v + "/save:" + v2;
            }
            return v;
        }

        string StepSimple(string title, string leaf, int timeout, string csvName)
        {
            Info("── " + title + " ──", 0);
            if (!eng.InvokeByLeaf(leaf)) return "?";
            bool wb;
            string m = eng.Wait("", 0, timeout, out wb);
            string v = Verdict(title, m, true);
            Csv(csvName, m.Length > 0 ? m : v);
            return v;
        }

        string Verdict(string what, string msg, bool wentBusy)
        {
            if (msg.Length > 0)
            {
                if (eng.LooksFail(msg)) { Info("  FAIL  " + what + ": " + msg, 2); return "FAIL"; }
                if (eng.LooksOk(msg)) { Info("  OK    " + what + ": " + msg, 1); return "OK"; }
                Info("  ?     " + what + ": " + msg, 3);
                return "?";
            }
            if (eng.Cancel) return "?";
            if (wentBusy) { Info("  ?     " + what + ": операція скінчилась, але напису не було", 3); return "?"; }
            Info("  ?     " + what + ": камера не відповіла (таймаут)", 3);
            return "?";
        }

        // ================================================= flashing
        void DoUsbTest()
        {
            PullUiToCfg();
            Run("тест USB", delegate
            {
                if (!Usb.IsAdmin()) { Info("немає прав адміністратора — USB не перемкнути", 2); return; }
                string id = Usb.InstanceId(cfg.UsbFilter);
                if (id.Length == 0) { Info("пристрій за фільтром '" + cfg.UsbFilter + "' не знайдено", 2); return; }
                Info("пристрій: " + id, 0);
                Info("USB off: " + Usb.Switch(cfg.UsbFilter, false), 0);
                Thread.Sleep(cfg.DelUsbOff);
                Info("USB on:  " + Usb.Switch(cfg.UsbFilter, true), 0);
                Thread.Sleep(cfg.DelUsbOn);
                string after = Usb.InstanceId(cfg.UsbFilter);
                Info(after.Length > 0 ? "камера повернулась: " + after : "камера не повернулась — перевір кабель", after.Length > 0 ? 1 : 2);
            });
        }

        void DoFlash()
        {
            PullUiToCfg();
            if (!cfg.AllowWrite)
            {
                MessageBox.Show(this,
                    "Угорі вікна постав галочку «дозволити запис у камеру».\r\nБез неї прошивка не запускається.",
                    "ThermalFill", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (cfg.F1Path.Length == 0 && cfg.F2Path.Length == 0) { Info("не вказано жодного файлу", 3); return; }
            if (cfg.F1Path.Length > 0 && !File.Exists(cfg.F1Path)) { Info("файл 1 не існує: " + cfg.F1Path, 2); return; }
            if (cfg.F2Path.Length > 0 && !File.Exists(cfg.F2Path)) { Info("файл 2 не існує: " + cfg.F2Path, 2); return; }

            string m = "Буде виконано:\r\n\r\n";
            if (cfg.F1Path.Length > 0) m += "  1) " + Path.GetFileName(cfg.F1Path) + "   →   " + cfg.F1Dev + "\r\n";
            if (cfg.F1Path.Length > 0 && cfg.F2Path.Length > 0)
                m += "  2) перепідключення камери: USB off → Reload → USB on → Reload → Connect\r\n";
            if (cfg.F2Path.Length > 0) m += "  3) " + Path.GetFileName(cfg.F2Path) + "   →   " + cfg.F2Dev + "\r\n";
            if (cfg.FlashThenCal) m += "  4) калібрування за налаштуваннями\r\n";
            m += "\r\nПродовжити?";
            if (MessageBox.Show(this, m, "Прошивка", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            List<RowSpec> pre = cfg.CalApplyParamsFirst ? PickedRows() : new List<RowSpec>();
            Run("прошивка", delegate
            {
                if (!eng.Ready()) { FlashBan("немає зв'язку з Thermal Cam", Theme.Fail); return; }
                eng.Focus();
                Thread.Sleep(250);
                if (lastSerial.Length == 0) lastSerial = Usb.Serial(cfg.UsbFilter);
                lastProduct = eng.ProductType();
                Info("══ прошивка. камера S/N " + (lastSerial.Length > 0 ? lastSerial : "?") + " ══", 0);
                FlashBan("прошивка триває…", Theme.Accent);
                Bar(0);

                if (cfg.F1Path.Length > 0)
                {
                    string r = FlashOne("файл 1", cfg.F1Type, cfg.F1Dev, cfg.F1Path);
                    Csv("flash-file1", r);
                    if (r != "OK")
                    {
                        FlashBan("файл 1 не записався: " + r, Theme.Fail);
                        Info("прошивку зупинено", 2);
                        return;
                    }
                }

                if (cfg.F1Path.Length > 0 && cfg.F2Path.Length > 0 && !eng.Cancel)
                {
                    Info("── перепідключення камери ──", 0);
                    FlashBan("перепідключення камери…", Theme.Warn);
                    if (Usb.IsAdmin()) Info("USB off: " + Usb.Switch(cfg.UsbFilter, false), 0);
                    else Info("ВІДКЛЮЧИ камеру від USB зараз (немає прав адміністратора)", 3);
                    Thread.Sleep(cfg.DelUsbOff);

                    PressNamed(cfg.BtnReload, "Reload");
                    Thread.Sleep(cfg.DelAfterReload);

                    if (Usb.IsAdmin()) Info("USB on: " + Usb.Switch(cfg.UsbFilter, true), 0);
                    else Info("ПІДКЛЮЧИ камеру назад", 3);
                    Thread.Sleep(cfg.DelUsbOn);

                    PressNamed(cfg.BtnReload, "Reload");
                    Thread.Sleep(cfg.DelAfterReload);

                    PressNamed(cfg.BtnConnect, "Connect");
                    Thread.Sleep(cfg.DelAfterConnect);
                    eng.Attach(false);
                    Info("── перепідключення завершено ──", 0);
                }

                if (cfg.F2Path.Length > 0 && !eng.Cancel)
                {
                    string r = FlashOne("файл 2", cfg.F2Type, cfg.F2Dev, cfg.F2Path);
                    Csv("flash-file2", r);
                    if (r != "OK") { FlashBan("файл 2 не записався: " + r, Theme.Fail); return; }
                }

                FlashBan("прошивка завершена", Theme.Ok);
                Info("══ прошивка завершена ══", 1);
                Bar(100);

                if (cfg.FlashThenCal && !eng.Cancel)
                {
                    Thread.Sleep(1500);
                    CalCore(pre);
                }
            });
        }

        void PressNamed(string name, string what)
        {
            if (name == null || name.Trim().Length == 0) { Info(what + ": кнопку не налаштовано — пропущено", 3); return; }
            object b = eng.FindButtonByName(name);
            if (b == null) { eng.GoPage("Main"); Thread.Sleep(400); b = eng.FindButtonByName(name); }
            if (b == null) { Info(what + ": кнопку '" + name + "' не знайдено", 2); return; }
            eng.Act(b);
            Info(what + ": натиснуто '" + name + "'", 1);
        }

        string FlashOne(string label, string type, string inDev, string path)
        {
            Info("── " + label + ": " + Path.GetFileName(path) + " → " + inDev + " ──", 0);
            if (!eng.GoPage("System function")) return "немає сторінки System function";
            if (!eng.GoTab("Data update")) return "немає вкладки Data update";

            object r = eng.FindByLeaf("radioButton_DataUpdate");
            if (r == null) return "radioButton_DataUpdate не знайдено";
            eng.SetByKind(r, "radio", "1");
            Thread.Sleep(500);

            if (type.Length > 0)
            {
                string e = eng.SetByKind(eng.FindByLeaf("comboBox_FileType"), "combo", type);
                if (e.Length > 0) { Info("  тип файлу: " + e, 2); return "тип файлу: " + e; }
                Info("  тип файлу: " + type, 0);
                Thread.Sleep(400);
            }
            if (inDev.Length > 0)
            {
                string e = eng.SetByKind(eng.FindByLeaf("lineEdit_PathInDevice"), "text", inDev);
                Info(e.Length == 0 ? "  адреса в пристрої: " + inDev : "  адреса в пристрої: " + e, e.Length == 0 ? 0 : 2);
            }
            string ep = eng.SetByKind(eng.FindByLeaf("lineEdit_DataFilePath"), "text", path.Replace('\\', '/'));
            if (ep.Length > 0) { Info("  шлях: " + ep, 2); return "шлях: " + ep; }
            Info("  шлях: " + path, 0);
            Thread.Sleep(400);

            object start = eng.FindByLeaf("pushButton_StartUpdate");
            if (start == null) return "кнопки 'Start updating' немає";
            if (!Engine.En(start)) return "кнопка 'Start updating' заблокована";
            eng.Act(start);
            Info("  натиснуто 'Start updating', чекаю…", 0);

            DateTime t0 = DateTime.UtcNow;
            double last = -1;
            List<string> seen = eng.Messages();
            string result = "";
            int tmo = cfg.FlashTimeout * 1000;
            while ((DateTime.UtcNow - t0).TotalMilliseconds < tmo && !eng.Cancel)
            {
                double pr = eng.Progress("progressBar_DataUpdateProcess");
                if (pr >= 0)
                {
                    Bar((int)pr);
                    if (Math.Abs(pr - last) >= 5) { last = pr; Info("  прогрес: " + pr.ToString("0") + "%", 0); }
                }
                List<string> now = eng.Messages();
                for (int i = 0; i < now.Count; i++)
                {
                    if (seen.Contains(now[i])) continue;
                    seen.Add(now[i]);
                    bool f = eng.LooksFail(now[i]), o = eng.LooksOk(now[i]);
                    Info("  повідомлення: " + now[i], f ? 2 : (o ? 1 : 0));
                    if (f) result = "FAIL: " + now[i];
                    else if (o && result.Length == 0) result = "OK";
                }
                if (result.Length > 0) break;
                Thread.Sleep(300);
            }
            if (eng.Cancel) return "зупинено";
            if (cfg.AutoOk) { Thread.Sleep(400); eng.CloseDialog(); }
            if (result.Length == 0) { Info("  таймаут: результату не видно", 2); return "TIMEOUT"; }
            Info("  " + label + ": " + result, result == "OK" ? 1 : 2);
            if (cfg.AutoOk) { Thread.Sleep(500); eng.CloseDialog(); }
            return result;
        }

        // ================================================= updates
        public const string Version = "1.1.0";

        void CheckUpdate(bool manual)
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    string repo = cfg.UpdRepo.Trim();
                    if (repo.Length == 0) { if (manual) Info("репозиторій оновлень не вказано", 3); return; }
                    string json = Http("https://api.github.com/repos/" + repo + "/releases/latest");
                    if (json == null) { if (manual) Info("не вдалося перевірити оновлення", 3); return; }
                    string tag = Between(json, "\"tag_name\":\"", "\"");
                    string url = FindAssetUrl(json, "ThermalFill.exe");
                    if (tag.Length == 0) { if (manual) Info("релізів поки немає", 0); return; }
                    string v = tag.TrimStart('v', 'V');
                    if (CompareVer(v, Version) <= 0)
                    {
                        if (manual) Info("встановлена версія " + Version + " — найсвіжіша", 1);
                        return;
                    }
                    Info("є нова версія: " + v + " (у тебе " + Version + ")", 3);
                    if (url.Length == 0) { Info("у релізі немає файлу ThermalFill.exe", 3); return; }
                    Ui2(delegate { OfferUpdate(v, url); });
                }
                catch (Exception ex) { if (manual) Info("перевірка оновлень: " + ex.Message, 2); }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OfferUpdate(string v, string url)
        {
            if (MessageBox.Show(this,
                "Доступна нова версія ThermalFill " + v + ".\r\nВстановлена: " + Version
                + "\r\n\r\nЗавантажити й оновити зараз? Програма перезапуститься.",
                "Оновлення", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            Run("оновлення", delegate { Update(url); });
        }

        void Update(string url)
        {
            string exe = Application.ExecutablePath;
            string tmp = exe + ".new";
            Info("завантажую " + url, 0);
            if (!Download(url, tmp)) { Info("завантаження не вдалося", 2); return; }
            long len = 0;
            try { len = new FileInfo(tmp).Length; } catch { }
            if (len < 20000) { Info("завантажений файл підозріло малий — оновлення скасовано", 2); try { File.Delete(tmp); } catch { } return; }
            Info("завантажено " + len + " байт, перезапускаюсь…", 1);

            string bat = Path.Combine(Path.GetTempPath(), "thermalfill-update.cmd");
            StringBuilder sb = new StringBuilder();
            sb.Append("@echo off\r\n");
            sb.Append("ping 127.0.0.1 -n 3 >nul\r\n");
            sb.Append(":wait\r\n");
            sb.Append("del \"" + exe + "\" >nul 2>&1\r\n");
            sb.Append("if exist \"" + exe + "\" ( ping 127.0.0.1 -n 2 >nul & goto wait )\r\n");
            sb.Append("move /y \"" + tmp + "\" \"" + exe + "\" >nul\r\n");
            sb.Append("start \"\" \"" + exe + "\"\r\n");
            sb.Append("del \"%~f0\" >nul 2>&1\r\n");
            try
            {
                File.WriteAllText(bat, sb.ToString(), Encoding.Default);
                ProcessStartInfo si = new ProcessStartInfo(bat);
                si.WindowStyle = ProcessWindowStyle.Hidden;
                si.UseShellExecute = true;
                Process.Start(si);
                Ui2(delegate { Application.Exit(); });
            }
            catch (Exception ex) { Info("оновлення: " + ex.Message, 2); }
        }

        static void Tls()
        {
            try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; }
            catch { }
        }

        static string Http(string url)
        {
            Tls();
            try
            {
                System.Net.HttpWebRequest r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                r.UserAgent = "ThermalFill/" + Version;
                r.Accept = "application/vnd.github+json";
                r.Timeout = 20000;
                using (System.Net.WebResponse resp = r.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        static bool Download(string url, string path)
        {
            Tls();
            try
            {
                System.Net.HttpWebRequest r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                r.UserAgent = "ThermalFill/" + Version;
                r.Timeout = 60000;
                r.AllowAutoRedirect = true;
                using (System.Net.WebResponse resp = r.GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[65536];
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                }
                return true;
            }
            catch { return false; }
        }

        static string Between(string s, string a, string b)
        {
            int i = s.IndexOf(a, StringComparison.Ordinal);
            if (i < 0) return "";
            i += a.Length;
            int j = s.IndexOf(b, i, StringComparison.Ordinal);
            return j < 0 ? "" : s.Substring(i, j - i);
        }

        static string FindAssetUrl(string json, string name)
        {
            int at = 0;
            while (true)
            {
                int i = json.IndexOf("\"browser_download_url\":\"", at, StringComparison.Ordinal);
                if (i < 0) return "";
                int s = i + 24;
                int e = json.IndexOf('"', s);
                if (e < 0) return "";
                string url = json.Substring(s, e - s);
                if (url.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)) return url;
                at = e;
            }
        }

        static int CompareVer(string a, string b)
        {
            string[] x = a.Split('.'), y = b.Split('.');
            for (int i = 0; i < 4; i++)
            {
                int xi = i < x.Length ? Num(x[i]) : 0;
                int yi = i < y.Length ? Num(y[i]) : 0;
                if (xi != yi) return xi > yi ? 1 : -1;
            }
            return 0;
        }

        static int Num(string s)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length && char.IsDigit(s[i]); i++) sb.Append(s[i]);
            int v;
            return int.TryParse(sb.ToString(), out v) ? v : 0;
        }

        // ================================================= hotkeys
        bool Hk(int id, string key)
        {
            uint vk = KeyVk(key);
            if (vk == 0) return false;
            try { return Native.RegisterHotKey(Handle, id, 0, vk); }
            catch { return false; }
        }

        void RegisterHotkeys()
        {
            UnregisterHotkeys();
            if (!cfg.HkEnabled) return;
            hkOn = true;
            List<string> parts = new List<string>();
            if (KeyVk(cfg.HkApply) != 0) parts.Add(cfg.HkApply + (Hk(HK_APPLY, cfg.HkApply) ? " застосувати" : " ЗАЙНЯТА"));
            if (KeyVk(cfg.HkCal) != 0) parts.Add(cfg.HkCal + (Hk(HK_CAL, cfg.HkCal) ? " калібрування" : " ЗАЙНЯТА"));
            if (KeyVk(cfg.HkStop) != 0) parts.Add(cfg.HkStop + (Hk(HK_STOP, cfg.HkStop) ? " стоп" : " ЗАЙНЯТА"));
            if (parts.Count == 0) { Info("гарячі клавіші не призначені", 0); return; }
            string s = string.Join(", ", parts.ToArray());
            Info("гарячі клавіші: " + s, s.IndexOf("ЗАЙНЯТА") >= 0 ? 3 : 1);
        }

        void UnregisterHotkeys()
        {
            if (!hkOn) return;
            hkOn = false;
            int[] ids = new int[] { HK_APPLY, HK_CAL, HK_STOP };
            for (int i = 0; i < ids.Length; i++)
            {
                try { Native.UnregisterHotKey(Handle, ids[i]); } catch { }
            }
        }

        void RefreshHotkeys() { UnregisterHotkeys(); if (cfg.HkEnabled) RegisterHotkeys(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                int id = m.WParam.ToInt32();
                if (id == HK_APPLY) { Info("[" + cfg.HkApply + "]", 0); DoApply(); }
                else if (id == HK_CAL) { Info("[" + cfg.HkCal + "]", 0); DoCalibration(); }
                else if (id == HK_STOP) { eng.Cancel = true; Info("[" + cfg.HkStop + "] СТОП", 3); }
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                if (MessageBox.Show(this, "Операція ще виконується. Все одно вийти?", "ThermalFill",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                { e.Cancel = true; return; }
                eng.Cancel = true;
            }
            UnregisterHotkeys();
            try { SaveAll(); } catch { }
            base.OnFormClosing(e);
        }
    }

    // ================================================================= entry
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("Помилка:\r\n\r\n" + e.Exception.ToString(), "ThermalFill",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try { Application.Run(new MainForm()); }
            catch (Exception ex)
            {
                MessageBox.Show("ThermalFill не запустився:\r\n\r\n" + ex.ToString(), "ThermalFill",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
