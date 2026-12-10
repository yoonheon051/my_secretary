// 포켓몬 도감·포켓몬 바꾸기 (Python 판 pet/collection.py)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace MySecretary
{
    public partial class Pet
    {
        static readonly Dictionary<string, string> DEX_TYPE_COLORS = new()
        {
            ["노말"] = "#a8a878", ["불꽃"] = "#f08030", ["물"] = "#6890f0", ["전기"] = "#f8d030", ["풀"] = "#78c850",
            ["얼음"] = "#98d8d8", ["격투"] = "#c03028", ["독"] = "#a040a0", ["땅"] = "#e0c068", ["비행"] = "#a890f0",
            ["에스퍼"] = "#f85888", ["벌레"] = "#a8b820", ["바위"] = "#b8a038", ["고스트"] = "#705898", ["드래곤"] = "#7038f8",
            ["악"] = "#705848", ["강철"] = "#b8b8d0", ["페어리"] = "#ee99ac",
        };

        Window dexWin;

        /// 그 포켓몬을 키운 기록 (레벨, 볼 이름, 친밀도). 함께한 적이 없으면 null
        (int lv, string ball, double aff)? SpeciesRecord(string sid)
        {
            double aff;
            if (sid == speciesId) aff = affection;
            else if (pets.TryGetValue(sid, out var rec)) aff = J.Num(rec, "affection", 0);
            else return null;
            int lv = 1 + (int)Math.Floor(aff / 10);
            var balls = speciesDefs[sid].Balls;
            var ball = balls.Where(b => lv >= b.Level).OrderByDescending(b => b.Level).FirstOrDefault() ?? balls[0];
            return (lv, speciesDefs[sid].HasBall ? ball.Name : null, aff);  // 볼이 없는 캐릭터는 null
        }

        /// 다른 포켓몬과 함께하기: 지금 포켓몬의 기록을 저장하고, 새 포켓몬이 볼에서 나옴. 바꿨으면 true
        bool SwitchSpecies(string sid)
        {
            var defs = Species.Defs();
            if (!defs.TryGetValue(sid, out var sp) || !sp.Ok || sid == speciesId) return false;
            if (inBall || pomoPhase == "focus" || shutdownAt != null || state is "toball" or "capture" or "release" or "focus")
            {
                Say("재우는 중이거나 종료 예고 중에는\n포켓몬을 바꿀 수 없어요.", 4);
                return false;
            }
            speciesDefs = defs;
            SavePet();  // 지금 포켓몬의 기록을 pets 에 저장
            speciesId = sid;
            species = sp;
            var cur = pets.TryGetValue(sid, out var c) ? c : new JsonObject { ["full"] = 80.0, ["mood"] = 80.0, ["affection"] = 0.0 };
            full = J.Num(cur, "full", 80);
            mood = J.Num(cur, "mood", 80);
            affection = J.Num(cur, "affection", 0);
            ballPick = IntOrNull(cur["ball"]);
            LoadCharacter();
            travelRoom = true;  // 아래에서 창 크기를 새로 맞추도록
            SetTravelRoom(false);
            lastSig = null;
            lastPos = null;
            ballSig = null;
            SetBallFront(false);
            surface = leftSurface = IntPtr.Zero;
            visit = null;
            PickMonitor();
            y = Ground();  // 창 높이가 포켓몬마다 달라서, 예전 높이 그대로면 발밑이 없다고 보고 떨어져 버림
            vx = vy = 0;
            inBall = true;  // 볼에서 새 포켓몬이 나오는 모습으로
            root.Hide();
            StartRelease(T.Now());
            SavePet();
            Say("나왔어요!", 4);
            return true;
        }

        class DexEntry
        {
            public SpeciesDef Def;
            public bool Current, Ready;
        }

        /// 도감에 올릴 포켓몬들 (번호 순)
        List<DexEntry> CollectionEntries()
        {
            speciesDefs = Species.Defs();
            return speciesDefs.Values.Select(sp => new DexEntry { Def = sp, Current = sp.Id == speciesId, Ready = sp.Ok })
                .OrderBy(e => e.Def.No == null).ThenBy(e => e.Def.No ?? 0).ThenBy(e => e.Def.Name, StringComparer.Ordinal).ToList();
        }

        /// 그림을 높이 target 근처로 줄여서
        Image Thumb(string path, double target)
        {
            var im = Img.TryLoad(path);
            if (im == null) return null;
            if (im.H > target * 1.2) im = im.Scaled(target / im.H);
            return new Image { Source = im.Src, Width = im.W, Height = im.H, Stretch = System.Windows.Media.Stretch.Uniform };
        }

        void ShowCollection()
        {
            if (dexWin != null)
            {
                dexWin.Activate();
                return;
            }
            var entries = CollectionEntries();
            var d = new DialogWindow("포켓몬 도감", 14, 12);
            dialog = dexWin = d;
            d.Closed += (s, e) =>
            {
                dexWin = null;
                if (dialog == d) dialog = null;
            };
            var f = d.Body;
            f.Children.Add(Ui.Lbl("포켓몬 도감", 12, true));
            var (lv, ball, _) = SpeciesRecord(speciesId).Value;
            f.Children.Add(Ui.M(Ui.Note($"함께하는 포켓몬: {species.Name} · Lv.{lv}" + (ball != null ? $" · {ball}" : "")), 0, 0, 0, 8));
            var main = new Grid();
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(440) });
            var listf = new StackPanel { Background = Theme.B(Theme.UI_FIELD) };
            var side = new Border
            {
                BorderBrush = Theme.B(Theme.UI_LINE), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top,
                Child = new ScrollViewer { MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = listf },
            };
            main.Children.Add(side);
            var detail = new StackPanel { Margin = new Thickness(14, 0, 0, 0), MinHeight = 480 };
            Grid.SetColumn(detail, 1);
            main.Children.Add(detail);
            f.Children.Add(main);
            var rows = new Dictionary<string, Border>();

            void Together(DexEntry e)
            {
                if (SwitchSpecies(e.Def.Id))
                {
                    d.Close();
                    After(100, ShowCollection);
                }
            }

            void Select(DexEntry e)
            {
                foreach (var (k, row) in rows)
                    row.Background = Theme.B(k == e.Def.Id ? Theme.UI_HOVER : Theme.UI_FIELD);
                detail.Children.Clear();
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                UIElement pic = (e.Def.Image != null ? Thumb(e.Def.Image, 110 * S) : null) is Image im
                    ? im : Ui.Lbl("(그림 없음)", 9, false, "#888888");
                if (pic is FrameworkElement fe)
                {
                    fe.Margin = new Thickness(0, 0, 12, 0);
                    if (fe is Image img2)
                    {
                        img2.Width /= S;
                        img2.Height /= S;
                    }
                }
                top.Children.Add(pic);
                var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                names.Children.Add(Ui.Lbl(e.Def.No != null ? $"No.{e.Def.No:000}" : "No.???", 9, false, "#777777"));
                names.Children.Add(Ui.Lbl(e.Def.Name + (e.Def.En.Length > 0 ? $"  {e.Def.En}" : ""), 13, true));
                names.Children.Add(Ui.Lbl(e.Def.Kind ?? "", 9, false, "#666666"));
                Grid.SetColumn(names, 1);
                top.Children.Add(names);
                detail.Children.Add(top);
                var chips = Ui.Row();
                chips.Margin = new Thickness(0, 8, 0, 0);
                foreach (var t in e.Def.Types)
                {
                    var chip = Ui.Lbl(t, 9, true, "white");
                    chip.Background = Theme.B(DEX_TYPE_COLORS.GetValueOrDefault(t, "#999999"));
                    chip.Padding = new Thickness(8, 1, 8, 1);
                    chip.Margin = new Thickness(0, 0, 4, 0);
                    chips.Children.Add(chip);
                }
                detail.Children.Add(chips);
                var desc = Ui.Lbl(e.Def.Desc.Length > 0 ? e.Def.Desc : "(설명이 아직 없어요)");
                desc.TextWrapping = TextWrapping.Wrap;
                desc.MaxWidth = 330;
                desc.HorizontalAlignment = HorizontalAlignment.Left;
                desc.Margin = new Thickness(0, 10, 0, 0);
                detail.Children.Add(desc);
                var rec = SpeciesRecord(e.Def.Id);
                detail.Children.Add(Ui.M(Ui.Note(rec != null ? $"키운 기록: Lv.{rec.Value.lv}" + (rec.Value.ball != null ? $" · {rec.Value.ball}" : "")
                    : "아직 함께한 적 없어요"), 0, 8, 0, 0));
                if (rec != null)  // 배부름·기분·친밀도 막대 (함께하지 않는 포켓몬은 마지막으로 헤어질 때 값)
                {
                    double vf, vm, va;
                    if (e.Current)
                    {
                        vf = full;
                        vm = mood;
                        va = affection;
                    }
                    else
                    {
                        var pet = pets.GetValueOrDefault(e.Def.Id);
                        vf = J.Num(pet, "full", 80);
                        vm = J.Num(pet, "mood", 80);
                        va = J.Num(pet, "affection", 0);
                    }
                    var bars = new Grid { Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                    for (int c = 0; c < 3; c++) bars.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    for (int r = 0; r < CARD_BARS.Length; r++)
                    {
                        var (key, label, color) = CARD_BARS[r];
                        double v = key == "full" ? vf : key == "mood" ? vm : va;
                        double frac;
                        string text, fill;
                        if (key == "affection")
                        {
                            frac = v % 10 / 10;
                            text = $"{(int)(v % 10)}/10";
                            fill = color;
                        }
                        else
                        {
                            bool low = v <= (key == "full" ? Cfg.HUNGRY_AT : Cfg.GRUMPY_AT);
                            frac = v / 100;
                            text = ((int)v).ToString();
                            fill = low ? CARD_LOW : color;
                        }
                        bars.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        var l = Ui.Lbl(label, 9, false, "#666666");
                        l.Width = 50;
                        Grid.SetRow(l, r);
                        bars.Children.Add(l);
                        var bar = new Border
                        {
                            Width = 150, Height = 10, Background = Theme.B(Theme.UI_TRACK), Margin = new Thickness(4, 3, 6, 3),
                            Child = new Rectangle { Width = Math.Round(150 * Math.Max(0, Math.Min(1, frac))), Fill = Theme.B(fill), HorizontalAlignment = HorizontalAlignment.Left },
                        };
                        Grid.SetRow(bar, r);
                        Grid.SetColumn(bar, 1);
                        bars.Children.Add(bar);
                        var tv = Ui.Lbl(text, 9, false, "#666666");
                        Grid.SetRow(tv, r);
                        Grid.SetColumn(tv, 2);
                        bars.Children.Add(tv);
                    }
                    detail.Children.Add(bars);
                }
                var btns = Ui.Row();
                btns.Margin = new Thickness(0, 10, 0, 0);
                if (e.Current)
                    btns.Children.Add(Ui.M(Ui.Lbl("함께하는 중 ✔", 10, true, Theme.UI_ACCENT), 0, 0, 10, 0));
                else if (e.Ready)
                    btns.Children.Add(Ui.M(Ui.Btn("함께 키우기", () => Together(e)), 0, 0, 6, 0));
                else
                    btns.Children.Add(Ui.M(Ui.Lbl("평소 모습 그림이 필요해요", 9, false, Theme.WARN), 0, 0, 10, 0));
                if (!string.IsNullOrEmpty(e.Def.Web))
                {
                    string u = e.Def.Web;
                    btns.Children.Add(Ui.Btn("웹 도감에서 보기", () => Win32.OpenUrl(u)));
                }
                detail.Children.Add(btns);
            }

            foreach (var e in entries)
            {
                var rowP = Ui.Row();
                var row = new Border { Background = Theme.B(Theme.UI_FIELD), Padding = new Thickness(6, 4, 6, 4), Cursor = Cursors.Hand, Child = rowP };
                UIElement pic = (e.Def.Image != null ? Thumb(e.Def.Image, 55 * S) : null) is Image im ? im : Ui.Lbl("?", 10, false, "#aaaaaa");
                if (pic is Image img3)
                {
                    img3.Width /= S;
                    img3.Height /= S;
                }
                else if (pic is FrameworkElement pf) pf.Width = 50;
                rowP.Children.Add(pic);
                string txt = e.Def.No != null ? $"#{e.Def.No:000}  {e.Def.Name}" : e.Def.Name;
                var lab = Ui.Lbl(txt + (e.Current ? "  ✔" : ""));
                lab.Width = 130;
                lab.VerticalAlignment = VerticalAlignment.Center;
                lab.Margin = new Thickness(6, 0, 0, 0);
                rowP.Children.Add(lab);
                rows[e.Def.Id] = row;
                row.MouseLeftButtonDown += (s, ev) =>
                {
                    if (ev.ClickCount == 2 && e.Ready && !e.Current) Together(e);
                    else Select(e);
                };
                listf.Children.Add(row);
            }
            var add = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            add.Children.Add(new Border { Height = 1, Background = Theme.B(Theme.UI_LINE), Margin = new Thickness(0, 0, 0, 8) });
            add.Children.Add(Ui.Note("새 포켓몬은 characters 폴더의 _양식 폴더를 복사해 이름을 바꾸고, species.json 을 고친 뒤\n"
                                    + "평소 모습 character.png 를 넣으면 도감에 나타나요. (자세한 설명은 _양식 안의 README.txt)"));

            void OpenDir()
            {
                Directory.CreateDirectory(Species.SPECIES_DIR);
                try { Process.Start(new ProcessStartInfo(Species.SPECIES_DIR) { UseShellExecute = true }); }
                catch (Exception) { }
            }

            var ob = Ui.Btn("characters 폴더 열기", OpenDir);
            ob.HorizontalAlignment = HorizontalAlignment.Left;
            ob.Margin = new Thickness(0, 6, 0, 0);
            add.Children.Add(ob);
            f.Children.Add(add);
            Select(entries.FirstOrDefault(e => e.Current) ?? entries[0]);  // 처음엔 함께하는 포켓몬
            d.Show();
            d.Activate();
        }
    }
}
