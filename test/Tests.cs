using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BoneGroupSync;
using PEPlugin;
using PEPlugin.Pmx;

/// <summary>PMXEditor本体のPMX実装(PmxEditorLib.dll)を使ってFrameSyncを検証する。
/// ファイルの読み書きはPMXEditorの外では動かないため、HostTest.csで確認する</summary>
static class Tests
{
    static int failed;

    static int Main(string[] args)
    {
#if STUB
        // GitHub Actionsのログで日本語が化けないようにする
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        B = new StubBuilder();
#else
        var root = Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var name = new AssemblyName(e.Name).Name + ".dll";
            var bits = IntPtr.Size == 8 ? "x64" : "x86";
            return new[] { @"Lib\PEPlugin", @"Lib\System", @"Lib\System\" + bits, @"Lib\SlimDX\" + bits }
                .Select(d => Path.Combine(root, d, name)).Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
        };
        LoadBuilder(root);
#endif
        RunAll();
        Console.WriteLine(failed == 0 ? "すべて成功" : failed + "件失敗");
        return failed == 0 ? 0 : 1;
    }

    static IPXPmxBuilder B;

#if !STUB
    // Mainに直接書くと、dllの探し方を登録する前にPEPlugin.dllが必要になって落ちる
    static void LoadBuilder(string root)
    {
        var lib = Assembly.LoadFrom(Path.Combine(root, @"Lib\System\PmxEditorLib.dll"));
        B = (IPXPmxBuilder)Activator.CreateInstance(lib.GetType("PEPlugin.PXPmxBuilder"), true);
    }
#endif

    static void RunAll()
    {
        Test("全く同じにし、余りは枠ごとの余ったボーンへ移す", () =>
        {
            var own = Model("Root:親|上:b,x,a|腕:y,c|他:z");
            var r = Run(own, "上:a,b|腕:c", true, true);
            Eq("Root:親|上:a,b|腕:c|他:z|上_余ったボーン:x|腕_余ったボーン:y", Dump(own));
            Eq(0, r.Warnings.Count);
        });
        Test("全く同じにしない場合は余りを後ろに残す", () =>
        {
            var own = Model("Root:親|上:x,b,y,a");
            Run(own, "上:a,b", false, true);
            Eq("Root:親|上:a,b,x,y", Dump(own));
        });
        Test("不足ボーンは警告して続行する", () =>
        {
            var own = Model("Root:親|上:b,a");
            var r = Run(own, "上:a,無,b", true, true);
            Eq("Root:親|上:a,b", Dump(own));
            Eq("モデルに存在しないボーンなのでスルーしました: 無 (表示枠: 上)", string.Join("/", r.Warnings));

            own = Model("Root:親|上:b,a");
            own.ModelInfo.ModelName = "初音ミク";
            r = Run(own, "上:a,無,b", true, true);
            Eq("初音ミクに存在しないボーンなのでスルーしました: 無 (表示枠: 上)", string.Join("/", r.Warnings));
        });
        Test("別の枠とRootにあるボーンも移す", () =>
        {
            var own = Model("Root:親|他:a,z|上:b");
            Run(own, "上:親,a,b", true, false);
            Eq("Root:|他:z|上:親,a,b", Dump(own));
        });
        Test("対象の枠どうしで移るボーンは余ったボーンに入れない", () =>
        {
            var own = Model("Root:親|上:a,b|腕:c");
            Run(own, "上:a|腕:b,c", true, true);
            Eq("Root:親|上:a|腕:b,c", Dump(own));
        });
        Test("並び順を合わせると同じ番号へ入れ、対象外は後ろへずらす", () =>
        {
            var own = Model("Root:親|他1:p|他2:q|腕:c|上:a");
            Run(own, "上:a|無視:n|腕:c", true, true, 0, 2);
            Eq("Root:親|上:a|他1:p|腕:c|他2:q", Dump(own));
        });
        Test("番号が足りなければ末尾へ入れる", () =>
        {
            var own = Model("Root:親|他:p,a");
            Run(own, "1:n|2:n|3:n|上:a", true, true, 3);
            Eq("Root:親|他:p|上:a", Dump(own));
        });
        Test("並び順を合わせない場合は既存を動かさず新しい枠を下に足す", () =>
        {
            var own = Model("Root:親|腕:c,x|上:a|他:n");
            Run(own, "新:n|上:a|腕:c", true, false);
            Eq("Root:親|腕:c|上:a|他:|新:n|腕_余ったボーン:x", Dump(own));
        });
        Test("全角と半角、大文字と小文字は別の名前として扱う", () =>
        {
            var own = Model("Root:親|上1:ボーン1,ボーン１,A,a");
            Run(own, "上1:ボーン１,a|上１:ボーン1", true, true);
            Eq("Root:親|上1:ボーン１,a|上１:ボーン1|上1_余ったボーン:A", Dump(own));
        });
        Test("2回実行しても結果が変わらない", () =>
        {
            var own = Model("Root:親|上:b,x,a");
            Run(own, "上:a,b", true, true);
            var once = Dump(own);
            Run(own, "上:a,b", true, true);
            Eq(once, Dump(own));
        });
        Test("既にある余ったボーンの枠へ追記する", () =>
        {
            var own = Model("Root:親|上_余ったボーン:w|上:x,a");
            Run(own, "上:a", true, false);
            Eq("Root:親|上_余ったボーン:w,x|上:a", Dump(own));
        });
        Test("移せるボーンがない枠は作らず警告する", () =>
        {
            var own = Model("Root:親|他:a");
            var r = Run(own, "新:無", true, true);
            Eq("Root:親|他:a", Dump(own));
            Eq(2, r.Warnings.Count);
        });
        Test("名前が重複していたら何も変えずに中止する", () =>
        {
            var own = Model("Root:親|上:b,a");
            var extra = B.Bone();
            extra.Name = "a";
            own.Bone.Add(extra);
            var r = Run(own, "上:a,b", true, true);
            Eq("Root:親|上:b,a", Dump(own));
            Eq("モデルのボーンの名前が重複しています: a", string.Join("/", r.Errors));
        });
        Test("もともと二重登録されていたボーンも1か所になる", () =>
        {
            var own = Model("Root:親|上:a,x|他:a,x");
            Run(own, "上:a", true, true);
            Eq("Root:親|上:a|他:x", Dump(own));
        });
        Test("モーフは枠に残し、表情枠・ボーンの順番・英語名を保つ", () =>
        {
            var own = Model("Root:親|上:b,x,a");
            var morph = B.Morph();
            morph.Name = "まばたき";
            own.Morph.Add(morph);
            own.ExpressionNode.Items.Add(B.MorphNodeItem(morph));
            own.Node[0].Items.Insert(0, B.MorphNodeItem(morph));
            own.Node[0].NameE = "upper";
            var bones = string.Join(",", own.Bone.Select(b => b.Name));
            Run(own, "上:a,b", true, true);
            Eq("Root:親|上:a,b,[まばたき]|上_余ったボーン:x", Dump(own));
            Eq(1, own.ExpressionNode.Items.Count);
            Eq("upper", own.Node[0].NameE);
            Eq(bones, string.Join(",", own.Bone.Select(b => b.Name)));
        });
        Test("空になった枠を削除してから番号を合わせ、元から空の枠とRootは残す", () =>
        {
            var own = Model("Root:親|消:a|元から空:|他:z|上:b,x");
            var r = Run(own, "n:n|上:親,a,b", true, true, true, 1);
            Eq("Root:|元から空:|上:親,a,b|他:z|上_余ったボーン:x", Dump(own));
            Eq("空になった表示枠: Root", string.Join("/", r.Warnings));
        });
        Test("対象の枠が空になった場合も削除し、他の枠の番号は変えない", () =>
        {
            var own = Model("Root:親|他:z|消:x|腕:c");
            Run(own, "消:無|腕:c", true, true, true);
            Eq("Root:親|他:z|腕:c|消_余ったボーン:x", Dump(own));
        });
        Test("余ったボーンの枠が一度空になっても、余りが入るなら削除しない", () =>
        {
            var own = Model("Root:親|上_余ったボーン:a|上:x");
            Run(own, "上:a", true, false, true);
            Eq("Root:親|上_余ったボーン:x|上:a", Dump(own));
        });
        Test("モーフが残る枠は削除しない", () =>
        {
            var own = Model("Root:親|他:a|上:b");
            var morph = B.Morph();
            morph.Name = "m";
            own.Morph.Add(morph);
            own.Node[0].Items.Add(B.MorphNodeItem(morph));
            Run(own, "上:a,b", true, false, true);
            Eq("Root:親|他:[m]|上:a,b", Dump(own));
        });
    }

    /// <summary>"Root:親|枠名:ボーン,ボーン" の形からモデルを作る。ボーンは出てきた順に登録する</summary>
    public static IPXPmx Model(string text)
    {
        var pmx = B.Pmx();
        pmx.RootNode.Name = "Root";
        pmx.RootNode.Items.Clear();
        pmx.ExpressionNode.Items.Clear();
        foreach (var part in text.Split('|'))
        {
            var pair = part.Split(':');
            var node = pmx.RootNode;
            if (pair[0] != "Root")
            {
                node = B.Node();
                node.Name = pair[0];
                pmx.Node.Add(node);
            }
            foreach (var name in pair[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var bone = pmx.Bone.FirstOrDefault(b => b.Name == name);
                if (bone == null)
                {
                    bone = B.Bone();
                    bone.Name = name;
                    pmx.Bone.Add(bone);
                }
                node.Items.Add(B.BoneNodeItem(bone));
            }
        }
        return pmx;
    }

    static SyncResult Run(IPXPmx own, string source, bool exact, bool align, params int[] selected)
    {
        return Run(own, source, exact, align, false, selected);
    }

    static SyncResult Run(IPXPmx own, string source, bool exact, bool align, bool removeEmptied, params int[] selected)
    {
        var model = Model(source);
        var target = selected.Length > 0 ? selected : Enumerable.Range(0, model.Node.Count).ToArray();
        var bones = own.Bone.ToList();
        var names = bones.Select(b => b.Name + "/" + b.NameE).ToList();
        var result = FrameSync.Apply(own, model, target, new SyncOptions { Exact = exact, AlignFrames = align, RemoveEmptied = removeEmptied }, B);
        // どの条件でも、ボーンの追加・削除・並べ替え・改名をしてはいけない
        if (!bones.SequenceEqual(own.Bone)) throw new Exception("ボーンの一覧が変わった");
        if (!names.SequenceEqual(own.Bone.Select(b => b.Name + "/" + b.NameE))) throw new Exception("ボーン名が変わった");
        return result;
    }

    static string Dump(IPXPmx pmx)
    {
        return string.Join("|", new[] { pmx.RootNode }.Concat(pmx.Node).Select(n => n.Name + ":"
            + string.Join(",", n.Items.Select(i => i.IsBone ? i.BoneItem.Bone.Name : "[" + i.MorphItem.Morph.Name + "]"))));
    }

    static void Eq(object expected, object actual)
    {
        if (!Equals(expected, actual)) throw new Exception("\n  期待: " + expected + "\n  実際: " + actual);
    }

    static void Test(string name, Action body)
    {
        try { body(); Console.WriteLine("OK   " + name); }
        catch (Exception ex) { failed++; Console.WriteLine("FAIL " + name + " " + ex); }
    }
}
