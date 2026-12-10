// 포켓몬 정의: 기본 포켓몬 + characters 폴더의 species.json 읽기, 볼 단계, 저장된 마지막 포켓몬
// Python 판 mascot/species.py 를 옮긴 것
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace MySecretary
{
    public class Ball
    {
        public int Level;
        public string Name;
        public string Style;
        public string[] Colors;  // 뚜껑 색, 무늬 색, 반짝임(세 번째) 색, 가운데 띠 색 (없으면 null)
    }

    public class PoseSpec
    {
        public string Eyes, Mouth, Image;  // 눈·입 모양, 따로 준 그림
        public List<string> Frames;        // eat / busy: 그림 여러 장
        public int Ms = 120;
    }

    public class CharCfg
    {
        public List<double[]> Eyes = new();
        public double[] Mouth, Beak, MouthBox;
        public string Face, Outline, Wing, WingGreen;

        public CharCfg Clone() => new()
        {
            Eyes = Eyes.Select(e => (double[])e.Clone()).ToList(),
            Mouth = (double[])Mouth?.Clone(),
            Beak = (double[])Beak?.Clone(),
            MouthBox = (double[])MouthBox?.Clone(),
            Face = Face,
            Outline = Outline,
            Wing = Wing,
            WingGreen = WingGreen,
        };
    }

    public class SpeciesDef
    {
        public string Id, Name, En = "", Kind = "", Desc = "", Web, Image;
        public int? No;
        public List<string> Types = new();
        public bool Builtin, Ok, Wings, HasBall = true;
        public CharCfg Cfg = new();
        public Dictionary<string, PoseSpec> Poses = new();
        public Ball[] Balls;
    }

    public static class Species
    {
        public static readonly string SPECIES_DIR = Path.Combine(Cfg.HERE, "characters");
        public const string ROWLET_ID = "rowlet";
        public const int TARGET_H = 110;  // 평소 모습 그림의 기준 높이(px). 이보다 훨씬 큰 그림은 이 높이로 줄여서 씀

        static Ball B(int lv, string name, string style, string c0, string c1, string c2, string c3)
            => new() { Level = lv, Name = name, Style = style, Colors = new[] { c0, c1, c2, c3 } };

        public static readonly Ball[] DEFAULT_BALLS =
        {
            B(1, "몬스터볼", "plain", "#e5322d", null, "#ff9a92", null),
            B(10, "슈퍼볼", "super", "#2f6fd8", "#e5322d", "#a9c8ff", null),
            B(20, "하이퍼볼", "hyper", "#2d2d33", "#ffd23f", "#9a9aab", null),
            B(30, "마스터볼", "master", "#8e44c6", "#ff8fdc", "#d9b3f5", null),
            B(40, "프리미어볼", "plain", "#f6f6f6", null, "#dcdcdc", "#d9382f"),
            B(50, "사파리볼", "safari", "#d9a05a", "#5f7f32", "#8a5a2c", null),
            B(60, "레벨볼", "level", "#26262b", "#ffc933", "#e0352b", null),
            B(70, "프렌드볼", "friend", "#3f9b4c", "#e2432f", "#a8dca8", null),
        };
        static readonly string[] BALL_STYLES = { "plain", "super", "hyper", "master", "safari", "level", "friend" };
        static readonly Dictionary<string, (string eyes, string mouth)> DEFAULT_POSES = new()
        {
            ["hungry"] = ("squint", "open"),
            ["sleep"] = ("closed", "none"),
            ["grumpy"] = ("half", "frown"),
        };
        static readonly string[] EYE_SHAPES = { "open", "closed", "squint", "half", "happy" };
        static readonly string[] MOUTH_SHAPES = { "none", "open", "frown", "flat", "smile" };

        static double[] Nums(JsonNode n, int count)
        {
            if (n is not JsonArray a || a.Count != count) return null;
            try { return a.Select(x => x.GetValue<double>()).ToArray(); }
            catch (Exception) { return null; }
        }

        /// species.json 의 balls → 레벨 순 목록. 잘못됐으면 기본 볼
        static Ball[] ParseBalls(JsonArray raw)
        {
            var outl = new List<Ball>();
            foreach (var b in raw ?? new JsonArray())
            {
                try
                {
                    var colors = (J.Arr(b, "colors")).Take(4).Select(x => x?.GetValue<string>()).ToList();
                    while (colors.Count < 4) colors.Add(null);
                    if (string.IsNullOrEmpty(colors[0])) continue;
                    string style = J.Str(b, "style");
                    if (!BALL_STYLES.Contains(style)) style = "plain";
                    var lvNode = b["level"];
                    if (lvNode == null) continue;
                    outl.Add(new Ball
                    {
                        Level = (int)lvNode.GetValue<double>(),
                        Name = J.Str(b, "name") is string nm && nm.Length > 0 ? nm : "볼",
                        Style = style,
                        Colors = colors.ToArray(),
                    });
                }
                catch (Exception) { }
            }
            outl = outl.OrderBy(b => b.Level).ToList();
            if (outl.Count > 0) outl[0].Level = 1;  // 맨 처음 볼은 처음부터
            return outl.Count > 0 ? outl.ToArray() : DEFAULT_BALLS;
        }

        static CharCfg ReadCharJson(string path)
        {
            var d = J.ReadFile(path);
            var c = new CharCfg();
            if (d == null) return c;
            foreach (var e in J.Arr(d, "eyes"))
            {
                var v = Nums(e, 4);
                if (v != null) c.Eyes.Add(v);
            }
            c.Mouth = Nums(d["mouth"], 2);
            c.Beak = Nums(d["beak"], 2);
            c.MouthBox = Nums(d["mouth_box"], 4);
            c.Face = J.Str(d, "face");
            c.Outline = J.Str(d, "outline");
            c.Wing = J.Str(d, "wing");
            c.WingGreen = J.Str(d, "wing_green");
            return c;
        }

        /// {id: 정의}. Ok 는 평소 모습 그림이 있어서 함께 키울 수 있는지
        public static Dictionary<string, SpeciesDef> Defs()
        {
            var defs = new Dictionary<string, SpeciesDef>
            {
                [ROWLET_ID] = new SpeciesDef
                {
                    Id = ROWLET_ID, No = 722, Name = "나몰빼미", En = "Rowlet", Kind = "풀깃 포켓몬", Types = new() { "풀", "비행" },
                    Web = "https://namu.wiki/w/나몰빼미", Builtin = true, Ok = true, Image = Cfg.CHAR_PNG, Wings = true,
                    Desc = "둥글둥글한 올빼미 포켓몬. 낮에는 햇빛을 받으며 힘을 모으고, 밤이 되면 소리 없이 날아다녀요. "
                           + "조용하지만 정이 많아서 돌봐 줄수록 곁에 오래 머물러요.",
                    Cfg = ReadCharJson(Cfg.CHAR_JSON),
                    // 나몰빼미는 사진으로 만든 그림을 씀 (다른 포켓몬은 눈·입 모양으로 바꿈)
                    Poses = new()
                    {
                        ["hungry"] = new PoseSpec { Image = Cfg.Resource("character_hungry.png") },
                        ["grumpy"] = new PoseSpec { Image = Cfg.Resource("character_grumpy.png") },
                        ["sleep"] = new PoseSpec { Image = Cfg.Resource("character_sleep.png") },
                    },
                    Balls = DEFAULT_BALLS,
                },
            };
            string[] names;
            try { names = Directory.GetDirectories(SPECIES_DIR).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
            catch (Exception) { names = Array.Empty<string>(); }
            foreach (var name in names)
            {
                string folder = Path.Combine(SPECIES_DIR, name);
                if (name.StartsWith("_") || name.StartsWith(".") || name == ROWLET_ID)
                    continue;
                var d = J.ReadFile(Path.Combine(folder, "species.json"));
                if (d == null) continue;
                string img = Path.Combine(folder, J.Str(d, "image") is string im && im.Length > 0 ? im : "character.png");
                var poses = new Dictionary<string, PoseSpec>();
                var given = J.Obj(d, "poses");
                foreach (var (pn, (eyes, mouth)) in DEFAULT_POSES)
                {
                    var spec = new PoseSpec { Eyes = eyes, Mouth = mouth };
                    var g = given?[pn] as JsonObject;
                    if (EYE_SHAPES.Contains(J.Str(g, "eyes"))) spec.Eyes = J.Str(g, "eyes");
                    if (MOUTH_SHAPES.Contains(J.Str(g, "mouth"))) spec.Mouth = J.Str(g, "mouth");
                    if (J.Str(g, "image") is string gi && gi.Length > 0 && File.Exists(Path.Combine(folder, gi)))
                        spec.Image = Path.Combine(folder, gi);
                    poses[pn] = spec;
                }
                // 그림이 있을 때만 쓰는 모습: eat 밥 먹을 때, busy Claude 가 작업 중일 때
                // image 는 PNG 하나, 또는 PNG 여러 장이 든 폴더(이름 순서대로 ms 밀리초마다 넘겨서 움직이는 그림)
                foreach (var pn in new[] { "eat", "busy" })
                {
                    if (given?[pn] is not JsonObject g || J.Str(g, "image") is not string gi || gi.Length == 0)
                        continue;
                    string path = Path.Combine(folder, gi);
                    List<string> files;
                    if (Directory.Exists(path))
                        files = Directory.GetFiles(path).Where(f => f.ToLowerInvariant().EndsWith(".png"))
                            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToList();
                    else
                        files = File.Exists(path) ? new List<string> { path } : new List<string>();
                    if (files.Count > 0)
                    {
                        int ms = 120;
                        try { ms = Math.Max(30, (int)(J.Num(g, "ms", 120) is double v && v > 0 ? v : 120)); }
                        catch (Exception) { }
                        poses[pn] = new PoseSpec { Frames = files, Ms = ms };
                    }
                }
                var eyesL = new List<double[]>();
                foreach (var e in J.Arr(d, "eyes"))
                {
                    var v = Nums(e, 4);
                    if (v != null) eyesL.Add(v);
                }
                var mouthV = Nums(d["mouth"], 2);
                int? no = null;
                if (d["no"] is JsonValue nv && nv.TryGetValue<double>(out var nd) && nd > 0 && nd == Math.Floor(nd)) no = (int)nd;
                defs[name] = new SpeciesDef
                {
                    Id = name, No = no,
                    Name = J.Str(d, "name") is string nm && nm.Length > 0 ? nm : name,
                    En = J.Str(d, "en") ?? "", Kind = J.Str(d, "kind") ?? "",
                    Types = J.Strings(J.Arr(d, "types")).ToList(), Desc = J.Str(d, "desc") ?? "", Web = J.Str(d, "web"),
                    Builtin = false, Ok = File.Exists(img), Image = File.Exists(img) ? img : null,
                    Wings = J.Bool(d, "wings", false), HasBall = J.Bool(d, "ball", true),  // ball: false 면 몬스터볼 없음
                    Poses = poses, Balls = ParseBalls(J.Arr(d, "balls")),
                    Cfg = new CharCfg
                    {
                        Eyes = eyesL, Mouth = mouthV, MouthBox = Nums(d["mouth_box"], 4), Beak = (double[])mouthV?.Clone(),
                        Face = J.Str(d, "face") is string f && f.Length > 0 ? f : "#f8f7f1",
                        Outline = J.Str(d, "outline") is string o && o.Length > 0 ? o : "#22201e",
                    },
                };
            }
            return defs;
        }

        /// save.json 에 적힌, 마지막으로 함께하던 포켓몬.
        /// 없어졌거나 그림이 없으면 settings_local.py 의 DEFAULT_SPECIES (그것도 없으면 나몰빼미)
        public static string PeekSpeciesId(Dictionary<string, SpeciesDef> defs)
        {
            var d = J.ReadFile(Cfg.SAVE_JSON);
            string sid = J.Str(d, "species");
            if (sid != null && defs.TryGetValue(sid, out var s) && s.Ok) return sid;
            string fb = Cfg.LocalSetting("DEFAULT_SPECIES", ROWLET_ID);
            return defs.TryGetValue(fb, out var f) && f.Ok ? fb : ROWLET_ID;
        }
    }
}
