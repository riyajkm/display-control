#:property TargetFramework=net10.0-windows10.0.19041.0
#:property PublishAot=false
#:property BuiltInComInteropSupport=true
#:property UseWindowsForms=true
#:property Nullable=disable
#:package System.Management@10.0.0
// Unit tests for the capabilities parser and brightness-matching curves, against the built app.
// Usage (from the repo root, after build.ps1):  dotnet run --file tests/unit.cs -- bin/DisplayControl.dll
using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Reflection;
var asm = Assembly.LoadFrom(System.IO.Path.GetFullPath(args.Length > 0 ? args[0] : "bin/DisplayControl.dll"));
var C = asm.GetType("DisplayControl.Capabilities");
int fails = 0;
void Check(string what, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
string Dump(object caps) {
  var vcp = (IDictionary)C.GetField("Vcp").GetValue(caps);
  var parts = new List<string>();
  foreach (DictionaryEntry e in vcp) { var l = (List<byte>)e.Value; parts.Add(((byte)e.Key).ToString("X2") + (l.Count > 0 ? "(" + string.Join(" ", l.Select(b => b.ToString("X2"))) + ")" : "")); }
  return string.Join(" ", parts);
}
object Parse(string s) => C.GetMethod("Parse").Invoke(null, new object[] { s });
bool Has(object c, byte code) => (bool)C.GetMethod("Has").Invoke(c, new object[] { code });
List<byte> Values(object c, byte code) => (List<byte>)C.GetMethod("Values").Invoke(c, new object[] { code });

var vs = Parse("(prot(monitor)type(LCD)model(VA2759SMH)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 0B 0C 10 12 14(01 08 06 05 04 0B) 16 18 1A 52 60(01 11) 62 6C 6E 70 87 8D(01 02) AC AE B2 B6 C6 C8 C9 CA(01 02) CC(02 03 04 0a 05 16 09 06 0C 07 0d 01) D6(01 04 05) DF E1(00 01))mswhql(1)asset_eep(40)mccs_ver(2.2))");
Console.WriteLine("ViewSonic: " + Dump(vs));
Check("VS model", (string)C.GetField("Model").GetValue(vs) == "VA2759SMH");
Check("VS contrast", Has(vs, 0x12));
Check("VS presets 01 08 06 05 04 0B", string.Join(" ", Values(vs, 0x14).Select(b => b.ToString("X2"))) == "01 08 06 05 04 0B");
Check("VS inputs 01 11", string.Join(" ", Values(vs, 0x60).Select(b => b.ToString("X2"))) == "01 11");
Check("VS lowercase hex in CC", Values(vs, 0xCC).Contains(0x0A) && Values(vs, 0xCC).Contains(0x0D));
Check("VS doesn't list FD", !Has(vs, 0xFD));

var msi = Parse("(prot(monitor)type(lcd)MStarcmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 08 0B 0C) 16 18 1A 52 60( 11 12 0F 10) AA(01 02) AC AE B2 B6 C6 C8 C9 D6( 05 ) DC(00 02 03 05 ) DF FD)mccs_ver(2.1)mswhql(1))");
Console.WriteLine("MSI: " + Dump(msi));
Check("MSI inputs with leading space", string.Join(" ", Values(msi, 0x60).Select(b => b.ToString("X2"))) == "11 12 0F 10");
Check("MSI D6( 05 )", string.Join(" ", Values(msi, 0xD6).Select(b => b.ToString("X2"))) == "05");
Check("MSI no volume 62", !Has(msi, 0x62));
Check("MSI no black level 6C", !Has(msi, 0x6C));
Check("MSI FD at end", Has(msi, 0xFD));
Check("MSI model absent", C.GetField("Model").GetValue(msi) == null);
Check("empty string", Dump(Parse("")) == "");
Check("garbage", Dump(Parse("vcp(10 12 1")) == "10 12");
Check("nested list", Dump(Parse("vcp(14(05 08(01 02) 0B) 10)")) == "14(05 08 0B) 10");

var M = asm.GetType("DisplayControl.Matching");
List<int[]> Make(params int[][] p) => (List<int[]>)M.GetMethod("MakeCurve").Invoke(null, new object[] { p.ToList() });
int ToP(List<int[]> c, int l) => (int)M.GetMethod("ToPercent").Invoke(null, new object[] { c, l });
int ToL(List<int[]> c, int p) => (int)M.GetMethod("ToLevel").Invoke(null, new object[] { c, p });
var curve = Make(new[] { 30, 20 }, new[] { 80, 60 });
Check("curve at points", ToP(curve, 30) == 20 && ToP(curve, 80) == 60);
Check("curve between", ToP(curve, 55) == 40);
Check("curve extrapolate low clamps", ToP(curve, 0) == 0);
Check("curve extrapolate high", ToP(curve, 100) == 76);
Check("inverse", ToL(curve, 40) == 55);
Check("no curve = identity", ToP(null, 37) == 37 && ToL(null, 37) == 37);
var bad = Make(new[] { 80, 30 }, new[] { 30, 50 });  // user set bright lower than dim
Check("monotonic fix", bad[0][0] == 30 && bad[1][1] > bad[0][1]);
var flat = Make(new[] { 30, 50 }, new[] { 30, 50 });
Check("duplicate level fixed", flat[1][0] > flat[0][0]);
var CB = asm.GetType("DisplayControl.ColorBalance");
double[] Mult(int w, int t) { var a = new object[] { w, t, 0.0, 0.0, 0.0 }; CB.GetMethod("Multipliers").Invoke(null, a); return new[] { (double)a[2], (double)a[3], (double)a[4] }; }
var n = Mult(0, 0); Check("colour neutral = 1/1/1", n[0] == 1 && n[1] == 1 && n[2] == 1);
var warm = Mult(50, 0); Check("warmer cuts blue, keeps red", warm[0] == 1 && warm[2] < 0.8);
var cool = Mult(-50, 0); Check("cooler cuts red, keeps blue", cool[2] == 1 && cool[0] < 0.8);
var mag = Mult(0, 50); Check("magenta cuts green", mag[1] < 0.8 && mag[0] == 1 && mag[2] == 1);
var grn = Mult(0, -50); Check("greener cuts red and blue", grn[1] == 1 && grn[0] < 1 && grn[2] < 1);
bool inRange = true; for (int w = -50; w <= 50; w += 10) for (int t = -50; t <= 50; t += 10) foreach (var v in Mult(w, t)) if (v < 0.5 || v > 1) inRange = false;
Check("all multipliers within 0.5..1 (never brighter, never crushed)", inRange);
Check("glued vcp tag still parsed", Dump(Parse("(prot(monitor)model(X)MStarvcp(10 12 16 18 1A))")) == "10 12 16 18 1A");
Check("standalone tag preferred over glued", Dump(Parse("(xvcp(02)vcp(10 12))")) == "10 12");
var triple = Make(new[] { 50, 10 }, new[] { 50, 20 }, new[] { 50, 30 });
Check("three equal levels become strictly rising", triple[0][0] < triple[1][0] && triple[1][0] < triple[2][0]);
var ST = asm.GetType("DisplayControl.Screen2");
var screensList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(ST));
object Scr(string name, int left) { var o = Activator.CreateInstance(ST); ST.GetField("Name").SetValue(o, name); ST.GetField("Bounds").SetValue(o, new System.Drawing.Rectangle(left, 0, 100, 100)); screensList.Add(o); return o; }
var right = Scr("DELL U2720Q", 2000); var lap = Scr("Laptop screen", -1920); var left = Scr("DELL U2720Q", 0);
asm.GetType("DisplayControl.Monitors").GetMethod("NameDuplicates", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { screensList });
string NameOf(object o) => (string)ST.GetField("Name").GetValue(o);
Check("identical monitors numbered left to right", NameOf(left) == "DELL U2720Q (1)" && NameOf(right) == "DELL U2720Q (2)");
Check("unique names unchanged", NameOf(lap) == "Laptop screen");

// Desktop layouts. Each screen: a path (72 bytes) with a source mode (position) and a target mode (64 bytes each).
var TL = asm.GetType("DisplayControl.TopologyLayout");
object Layout(params (int id, int x, int y, int mirrorOf)[] scr) {
  var paths = new List<byte>(); var modes = new List<byte>(); var srcOf = new List<int>();
  void Put(byte[] b, int at, int v) => BitConverter.GetBytes(v).CopyTo(b, at);
  foreach (var s in scr) {
    int src;
    if (s.mirrorOf >= 0) src = srcOf[s.mirrorOf];
    else { src = modes.Count / 64; var sm = new byte[64]; Put(sm, 0, 1); Put(sm, 28, s.x); Put(sm, 32, s.y); modes.AddRange(sm); }
    srcOf.Add(src);
    int tgt = modes.Count / 64; var tm = new byte[64]; Put(tm, 0, 2); Put(tm, 4, s.id); modes.AddRange(tm);
    var p = new byte[72]; Put(p, 12, src); Put(p, 28, s.id); Put(p, 32, tgt); paths.AddRange(p);
  }
  return Activator.CreateInstance(TL, paths.ToArray(), modes.ToArray());
}
object Without(object l, params int[] skip) => TL.GetMethod("Without").Invoke(l, new object[] { skip });
string Show(object l) {
  var p = (byte[])TL.GetField("Paths").GetValue(l); var m = (byte[])TL.GetField("Modes").GetValue(l); var r = new List<string>();
  for (int i = 0; i < p.Length; i += 72) {
    int I(byte[] b, int at) => BitConverter.ToInt32(b, at);
    int src = I(p, i + 12) * 64, tgt = I(p, i + 32) * 64, id = I(p, i + 28);
    r.Add((I(m, tgt + 4) == id && I(m, src) == 1 ? "" : "BROKEN") + id + "@" + I(m, src + 28) + "," + I(m, src + 32));
  }
  return string.Join(" ", r) + " modes=" + m.Length / 64;
}
var two = Layout((1, 0, 0, -1), (2, 836, -1080, -1));
Check("second screen off: main stays put", Show(Without(two, 1)) == "1@0,0 modes=2");
Check("main screen off: the other moves to 0,0", Show(Without(two, 0)) == "2@0,0 modes=2");
Check("original layout untouched", Show(two) == "1@0,0 2@836,-1080 modes=4");
var three = Layout((1, -1920, 0, -1), (2, 0, 0, -1), (3, 1920, 100, -1));
Check("three screens, main off: relative positions kept", Show(Without(three, 1)) == "1@0,0 3@3840,100 modes=4");
Check("three screens, two off", Show(Without(three, 0, 1)) == "3@0,0 modes=2");
Check("nothing off = same layout", Show(Without(three)) == Show(three));
var mirrored = Layout((1, 0, 0, -1), (2, 0, 0, 0), (3, 1920, 0, -1));
Check("one of a mirrored pair off: the other keeps the shared area", Show(Without(mirrored, 0)) == "2@0,0 3@1920,0 modes=4");

var HK = asm.GetType("DisplayControl.Hotkeys");
string Key(string t) { var a = new object[] { t, 0u, System.Windows.Forms.Keys.None }; return (bool)HK.GetMethod("TryParse").Invoke(null, a) ? a[1] + ":" + a[2] : "no"; }
string Fmt(System.Windows.Forms.Keys k) => (string)HK.GetMethod("Format").Invoke(null, new object[] { k });
const System.Windows.Forms.Keys CA = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt;
Check("hotkey Ctrl+Alt+1", Key("Ctrl+Alt+1") == "3:D1");
Check("hotkey round trip", Fmt(CA | System.Windows.Forms.Keys.D1) == "Ctrl+Alt+1" && Key(Fmt(CA | System.Windows.Forms.Keys.Shift | System.Windows.Forms.Keys.F9)) == "7:F9");
Check("no hotkey", Key("") == "no" && Key(null) == "no");
Check("hotkey needs Ctrl or Alt", Key("A") == "no" && Key("Shift+A") == "no" && Fmt(System.Windows.Forms.Keys.A) == null);
Check("bad hotkey text", Key("Ctrl+") == "no" && Key("Ctrl+Alt") == "no" && Key("Ctrl+A+B") == "no" && Key("Ctrl+65") == "no");
Check("modifiers alone aren't a hotkey", Fmt(CA | System.Windows.Forms.Keys.Menu) == null);
double Dim(int l) => (double)HK.Assembly.GetType("DisplayControl.Dimmer").GetMethod("Opacity").Invoke(null, new object[] { l });
Check("software dimming: 100 leaves the picture alone, 0 stays readable", Dim(100) == 0 && Dim(0) == 0.8 && Dim(-5) == 0.8 && Dim(200) == 0 && Dim(30) > Dim(60));
var S2 = HK.Assembly.GetType("DisplayControl.Screen2");
object Soft(bool soft, bool ddcOk) { var x = Activator.CreateInstance(S2, true); foreach (var (f, v) in new (string, object)[] { ("Id", "TEST-SOFT"), ("Name", "T"), ("Kind", "DDC"), ("Soft", soft), ("DdcOk", ddcOk), ("Caps", HK.Assembly.GetType("DisplayControl.Capabilities").GetMethod("Parse").Invoke(null, new object[] { "(vcp(10 16 18 1A))" })) }) S2.GetField(f).SetValue(x, v); return x; }
bool Gains(object x) => (bool)HK.Assembly.GetType("DisplayControl.ColorBalance").GetMethod("UsesGains").Invoke(null, new[] { x });
Check("no colour commands to a software-dimmed monitor that doesn't answer", !Gains(Soft(true, false)) && Gains(Soft(true, true)) && Gains(Soft(false, false)));
M.GetMethod("Save").Invoke(null, new object[] { Soft(false, true), Make(new[] { 30, 10 }, new[] { 80, 50 }) });
Check("software dimming has its own matching curve", M.GetMethod("CurveFor").Invoke(null, new[] { Soft(true, true) }) == null && M.GetMethod("CurveFor").Invoke(null, new[] { Soft(false, true) }) != null);
var UP = HK.Assembly.GetType("DisplayControl.Updater");
string Rel(string tag, string extra = "", string name = "DisplayControl-2.0.0-setup.exe", string url = "https://github.com/riyajkm/display-control/releases/download/v2.0.0/a.exe", string digest = null) =>
    "{\"tag_name\":\"" + tag + "\"" + extra + ",\"assets\":[{\"name\":\"x.zip\"},{\"name\":\"" + name + "\",\"size\":5,\"browser_download_url\":\"" + url + "\",\"digest\":\"" + (digest ?? "sha256:" + new string('a', 64)) + "\"}]}";
object Upd(string json) => UP.GetMethod("Parse").Invoke(null, new object[] { json });
Check("update found", Upd(Rel("v2.0.0")) is object u && u.GetType().GetField("Version").GetValue(u).ToString() == "2.0.0");
Check("no update from a draft, pre-release or odd tag", Upd(Rel("v2.0.0", ",\"draft\":true")) == null && Upd(Rel("v2.0.0", ",\"prerelease\":true")) == null && Upd(Rel("latest")) == null);
object Url(string json) { var x = Upd(json); return x == null ? "no release" : x.GetType().GetField("Url").GetValue(x); }
Check("setup file for the version is used", ((string)Url(Rel("v2.0.0"))).EndsWith("/v2.0.0/a.exe"));
Check("no download without a setup file for that version", Url(Rel("v2.0.1")) == null && Url("{\"tag_name\":\"v2.0.0\"}") == null);
Check("no download from another site or without a fingerprint", Url(Rel("v2.0.0", url: "https://github.com/someone/else/releases/download/a.exe")) == null && Url(Rel("v2.0.0", digest: "")) == null);
bool Same(string content, long size, string sha) { var r = Activator.CreateInstance(UP.GetNestedType("Release")); r.GetType().GetField("Size").SetValue(r, size); r.GetType().GetField("Sha256").SetValue(r, sha); return ((System.Threading.Tasks.Task<bool>)UP.GetMethod("Matches").Invoke(null, new object[] { new System.IO.MemoryStream(System.Text.Encoding.ASCII.GetBytes(content)), r })).Result; }
const string AbcSha = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
Check("only the published file is accepted", Same("abc", 3, AbcSha) && !Same("abd", 3, AbcSha) && !Same("abc", 4, AbcSha));
bool Safe(string k) => (bool)HK.GetMethod("IsSafe").Invoke(null, new object[] { k });
Check("hotkey can't take over copy or paste", !Safe("Ctrl+C") && !Safe("Alt+E") && Safe("Ctrl+Alt+C") && Safe("Ctrl+Shift+C") && Safe("Ctrl+F9"));
string Next(int a, int b, params string[] used) => (string)HK.GetMethod("NextDefault").Invoke(null, new object[] { new List<string>(used), a, b });
bool Types(string k) => (bool)HK.GetMethod("TypesCharacter").Invoke(null, new object[] { k });
if (!Types("Ctrl+Alt+2")) Check("next free default", Next(1, 9, "Ctrl+Alt+1", "Ctrl+Alt+3") == "Ctrl+Alt+2");
Check("defaults never type a character", !Types(Next(0, 0)) && !Types(Next(1, 9)));
Check("no default left", Next(0, 0, "Ctrl+Alt+0") == "");
Check("Ctrl alone never types a character", !Types("Ctrl+0"));
Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED"); return fails == 0 ? 0 : 1;

