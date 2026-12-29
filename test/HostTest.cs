using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BoneGroupSync;
using PEPlugin;
using PEPlugin.Pmx;

/// <summary>
/// PMXEditorのコピーの中で起動時に動き、読み込み・画面・更新・保存・元に戻すを確認する。test-host.ps1から使う
/// </summary>
public class HostTest : PEPluginClass
{
    private Timer timer;
    private readonly List<string> log = new List<string>();

    public HostTest() { m_option = new PEPluginOption(true, false, ""); }

    public override void Run(IPERunArgs args)
    {
        if (!args.IsBootup) return;
        var connector = args.Host.Connector;
        timer = new Timer { Interval = 3000 };
        timer.Tick += delegate
        {
            timer.Stop();
            try { Check(connector); log.Add("DONE"); }
            catch (Exception ex) { log.Add("FAIL " + ex); }
            File.WriteAllLines(Env("LOG"), log);
        };
        timer.Start();
    }

    private static string Env(string name) { return Environment.GetEnvironmentVariable("BGS_" + name); }

    private void Check(IPEConnector connector)
    {
        var dir = Env("DIR");
        var sourcePath = Path.Combine(dir, "source.pmx");
        var ownPath = Path.Combine(dir, "own.pmx");
        var savedPath = Path.Combine(dir, "saved.pmx");
        var longPath = Path.Combine(dir, "long.pmx");
        var sample = Make(connector, "Root:親|新:n|上:a,無,b", "親,a,b,n,無");
        sample.ModelInfo.ModelName = "とても長い名前の見本A&B衣装違い配布用モデル";
        sample.ToFile(longPath);
        sample.ModelInfo.ModelName = "初音ミク";
        sample.ToFile(sourcePath);
        Make(connector, "Root:親|他:z,n|上:b,x,a", "親,z,b,x,a,n").ToFile(ownPath);

        var blank = Dump(connector.Pmx.GetCurrentState());
        using (var form = new SyncForm(connector))
        {
            form.Show();
            form.LoadSource(longPath);
            form.SetAll(true);
            Eq("自モデルがなければ実行ボタンを押せない", false, form.CanRun);
            form.Execute();
            Eq("自モデルがなければ何も変わらない", blank, Dump(connector.Pmx.GetCurrentState()));
            Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(dir, "no-model.png"));
            }
        }

        Eq("ファイルを開ける", true, connector.Form.OpenPMXFile(ownPath));
        var before = Dump(connector.Pmx.GetCurrentState());
        Eq("開いた直後", "Root:親|他:z,n|上:b,x,a", before);
        var othersBefore = Others(connector.Pmx.GetCurrentState());
        var undo = connector.Form.UndoCount;

        using (var form = new SyncForm(connector))
        {
            form.Show();
            form.LoadSource(sourcePath);
            form.Execute();
            Eq("初期状態は何も選ばれておらず、実行しても変わらない", before, Dump(connector.Pmx.GetCurrentState()));
            form.SetAll(true);
            Eq("自モデルがあれば実行ボタンを押せる", true, form.CanRun);
            form.Execute();
            Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(dir, "form.png"));
            }
        }
        const string expected = "Root:親|新:n|上:a,b|他:z|上_余ったボーン:x";
        Eq("画面から実行", expected, Dump(connector.Pmx.GetCurrentState()));
        Eq("表示枠以外は不変", othersBefore, Others(connector.Pmx.GetCurrentState()));
        connector.Form.SavePMXFile(savedPath);
        Eq("保存して読み直し", expected, Dump(Load(savedPath)));
        log.Add("INFO UndoCount " + undo + " -> " + connector.Form.UndoCount);
        connector.Form.Undo();
        Eq("元に戻す", before, Dump(connector.Pmx.GetCurrentState()));

        var own = connector.Pmx.GetCurrentState();
        var source = Make(connector, "Root:n|上:親,a", "n,親,a");
        FrameSync.Apply(own, source, new[] { 0 }, new SyncOptions(), PEStaticBuilder.Pmx);
        connector.Pmx.Update(own);
        const string empty = "Root:|上:親,a|他:z,n|上_余ったボーン:b,x";
        Eq("空のRoot", empty, Dump(connector.Pmx.GetCurrentState()));
        connector.Form.SavePMXFile(savedPath);
        Eq("空のRootを保存して読み直し", empty, Dump(Load(savedPath)));
        Eq("空のRootのファイルを開ける", true, connector.Form.OpenPMXFile(savedPath));
        Eq("空のRootのファイルを開いた直後", empty, Dump(connector.Pmx.GetCurrentState()));

        CheckOthersUntouched(connector, dir, sourcePath);
    }

    /// <summary>
    /// 各種データを持つモデルで実行し、表示枠を元の並びに書き戻すと、保存したファイルが実行前と完全に一致することを確認する
    /// </summary>
    private void CheckOthersUntouched(IPEConnector connector, string dir, string sourcePath)
    {
        var b = PEStaticBuilder.Pmx;
        var rich = Load(Env("BASE"));
        var frames = Make(connector, "Root:親|他:z,n|上:b,x,a", "親,z,b,x,a,n");
        foreach (var bone in frames.Bone) rich.Bone.Add(bone);
        foreach (var node in frames.Node) rich.Node.Add(node);
        var bones = frames.Bone;
        bones[1].Parent = bones[0];
        bones[1].Position = new PEPlugin.SDX.V3(0.1f, 1.23456f, -3.3f);
        bones[2].IsIK = true;
        bones[2].IK.Target = bones[3];
        bones[2].IK.LoopCount = 7;
        bones[2].IK.Links.Add(b.IKLink(bones[4]));
        bones[5].IsAppendRotation = true;
        bones[5].AppendParent = bones[4];
        bones[5].AppendRatio = 0.3f;
        var vertex = rich.Vertex[0];
        vertex.Bone1 = bones[0]; vertex.Weight1 = 0.7f;
        vertex.Bone2 = bones[1]; vertex.Weight2 = 0.3f;
        var morph = b.Morph();
        morph.Name = "頂点モーフ";
        morph.Kind = MorphKind.Vertex;
        morph.Offsets.Add(b.VertexMorphOffset(vertex, new PEPlugin.SDX.V3(0.1f, 0.2f, 0.3f)));
        rich.Morph.Add(morph);
        rich.ExpressionNode.Items.Add(b.MorphNodeItem(morph));
        for (var i = 0; i < 2; i++)
        {
            var body = b.Body();
            body.Name = "剛体" + i;
            body.Bone = bones[i];
            body.Mass = 0.123f;
            rich.Body.Add(body);
        }
        var joint = b.Joint();
        joint.Name = "J";
        joint.BodyA = rich.Body[0];
        joint.BodyB = rich.Body[1];
        rich.Joint.Add(joint);

        var richPath = Path.Combine(dir, "rich.pmx");
        rich.ToFile(richPath);
        connector.Form.OpenPMXFile(richPath);
        var state = connector.Pmx.GetCurrentState();
        log.Add("INFO 頂点" + state.Vertex.Count + " 材質" + state.Material.Count + " ボーン" + state.Bone.Count
            + " モーフ" + state.Morph.Count + " 剛体" + state.Body.Count + " Joint" + state.Joint.Count);
        var original = Dump(state);
        var beforePath = Path.Combine(dir, "before.pmx");
        connector.Form.SavePMXFile(beforePath);

        using (var form = new SyncForm(connector))
        {
            form.LoadSource(sourcePath);
            form.SetAll(true);
            form.Execute();
        }
        var after = connector.Pmx.GetCurrentState();
        Eq("各種データを持つモデルで並びが変わる", true, Dump(after) != original);
        var afterPath = Path.Combine(dir, "after.pmx");
        connector.Form.SavePMXFile(afterPath);

        after.Node.Clear();
        foreach (var part in original.Split('|').Skip(1))
        {
            var pair = part.Split(':');
            var node = b.Node();
            node.Name = pair[0];
            foreach (var name in pair[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                node.Items.Add(b.BoneNodeItem(after.Bone.First(x => x.Name == name)));
            after.Node.Add(node);
        }
        after.RootNode.Items.Clear();
        foreach (var item in state.RootNode.Items)
            after.RootNode.Items.Add(b.BoneNodeItem(after.Bone[state.Bone.IndexOf(item.BoneItem.Bone)]));
        connector.Pmx.Update(after);
        var restoredPath = Path.Combine(dir, "restored.pmx");
        connector.Form.SavePMXFile(restoredPath);
        var x1 = File.ReadAllBytes(beforePath);
        Eq("実行後のファイルは実行前と異なる", false, x1.SequenceEqual(File.ReadAllBytes(afterPath)));
        Eq("表示枠を戻すと実行前とバイト単位で一致", true, x1.SequenceEqual(File.ReadAllBytes(restoredPath)));
    }

    private static IPXPmx Load(string path)
    {
        var pmx = PEStaticBuilder.Pmx.Pmx();
        pmx.FromFile(path);
        return pmx;
    }

    private static IPXPmx Make(IPEConnector connector, string frames, string bones)
    {
        var pmx = Load(Env("BASE"));
        pmx.Bone.Clear();
        pmx.Node.Clear();
        pmx.RootNode.Items.Clear();
        // 頂点などが元のボーンを参照しているので空にする
        pmx.Vertex.Clear();
        pmx.Material.Clear();
        pmx.Morph.Clear();
        pmx.ExpressionNode.Items.Clear();
        pmx.Body.Clear();
        pmx.Joint.Clear();
        foreach (var name in bones.Split(','))
        {
            var bone = PEStaticBuilder.Pmx.Bone();
            bone.Name = name;
            bone.NameE = "en_" + name;
            pmx.Bone.Add(bone);
        }
        foreach (var part in frames.Split('|'))
        {
            var pair = part.Split(':');
            var node = pmx.RootNode;
            if (pair[0] != "Root")
            {
                node = PEStaticBuilder.Pmx.Node();
                node.Name = pair[0];
                pmx.Node.Add(node);
            }
            foreach (var name in pair[1].Split(','))
                node.Items.Add(PEStaticBuilder.Pmx.BoneNodeItem(pmx.Bone.First(b => b.Name == name)));
        }
        return pmx;
    }

    private static string Dump(IPXPmx pmx)
    {
        return string.Join("|", new[] { pmx.RootNode }.Concat(pmx.Node).Select(n => n.Name + ":"
            + string.Join(",", n.Items.Select(i => i.IsBone ? i.BoneItem.Bone.Name : "[morph]"))));
    }

    private static string Others(IPXPmx pmx)
    {
        return pmx.ModelInfo.ModelName + "|" + string.Join(",", pmx.Bone.Select(b => b.Name + "/" + b.NameE + "/" + b.Position))
            + "|" + pmx.Vertex.Count + "|" + pmx.Material.Count + "|" + pmx.Morph.Count + "|" + pmx.Body.Count + "|" + pmx.Joint.Count;
    }

    private void Eq(string name, object expected, object actual)
    {
        log.Add(Equals(expected, actual) ? "OK   " + name : "FAIL " + name + "\n  期待: " + expected + "\n  実際: " + actual);
    }
}