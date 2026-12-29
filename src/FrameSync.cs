using System;
using System.Collections.Generic;
using System.Linq;
using PEPlugin;
using PEPlugin.Pmx;

namespace BoneGroupSync
{
    public class SyncOptions
    {
        /// <summary>同名の表示枠をサンプルと全く同じにする(余ったボーンは「_余ったボーン」へ移す)</summary>
        public bool Exact = true;

        /// <summary>表示枠自体の並び順もサンプルに合わせる</summary>
        public bool AlignFrames = true;

        /// <summary>この実行で空になった表示枠を削除する(Rootは対象外)</summary>
        public bool RemoveEmptied = true;
    }

    public class SyncResult
    {
        /// <summary>空でなければ、何も変更せずに中止している</summary>
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Infos = new List<string>();
    }

    /// <summary>
    /// 表示枠の並び順をサンプルから自モデルへ写す。
    /// 変更するのは own.Node と own.RootNode.Items だけで、ボーンなど他のデータには触れない。
    /// 名前はすべて序数比較(全角半角・大文字小文字を区別)で照合する。
    /// </summary>
    public static class FrameSync
    {
        public const string LeftoverSuffix = "_余ったボーン";

        /// <param name="selected">対象にする表示枠の source.Node 内での番号</param>
        public static SyncResult Apply(IPXPmx own, IPXPmx source, IEnumerable<int> selected,
            SyncOptions options, IPXPmxBuilder builder)
        {
            var result = new SyncResult();
            var indices = selected.Distinct().OrderBy(i => i).ToList();
            var sourceFrames = indices.Select(i => source.Node[i]).ToList();

            CheckDuplicates(own, source, sourceFrames, options, result);
            if (result.Errors.Count > 0) return result;

            // モデル名が空のPMXもある
            var ownName = string.IsNullOrWhiteSpace(own.ModelInfo.ModelName) ? "モデル" : own.ModelInfo.ModelName.Trim();
            // サンプルの並びを、自モデルのボーンに置き換える
            var ownBones = new Dictionary<string, IPXBone>(StringComparer.Ordinal);
            foreach (var bone in own.Bone)
            {
                if (!ownBones.ContainsKey(bone.Name)) ownBones.Add(bone.Name, bone);
            }
            var inExpression = new HashSet<IPXBone>(BonesOf(own.ExpressionNode));
            var claimed = new HashSet<IPXBone>();
            var desired = new List<List<IPXBone>>();
            foreach (var frame in sourceFrames)
            {
                var bones = new List<IPXBone>();
                foreach (var sourceBone in BonesOf(frame))
                {
                    IPXBone bone;
                    if (!ownBones.TryGetValue(sourceBone.Name, out bone))
                    {
                        result.Warnings.Add(ownName + "に存在しないボーンなのでスルーしました: " + sourceBone.Name + " (表示枠: " + frame.Name + ")");
                    }
                    else if (inExpression.Contains(bone))
                    {
                        result.Warnings.Add("表情の枠に入っているため移動しなかったボーン: " + bone.Name);
                    }
                    else if (!claimed.Add(bone))
                    {
                        result.Warnings.Add("サンプルで複数回登録されているため最初の1つだけ使ったボーン: " + bone.Name);
                    }
                    else
                    {
                        bones.Add(bone);
                    }
                }
                desired.Add(bones);
            }

            // 移すボーンを今の場所(Rootを含む)から外す
            var ownFrames = own.Node.ToList();
            var filledBefore = ownFrames.Where(f => f.Items.Count > 0).ToList();
            var rootHadItems = own.RootNode.Items.Count > 0;
            RemoveBones(own.RootNode, claimed);
            foreach (var frame in ownFrames) RemoveBones(frame, claimed);

            // 対象の表示枠を埋める
            var targets = new List<IPXNode>();
            for (var i = 0; i < sourceFrames.Count; i++)
            {
                var target = FindFrame(ownFrames, sourceFrames[i].Name);
                if (target == null)
                {
                    if (desired[i].Count == 0)
                    {
                        result.Warnings.Add("移せるボーンがないため作らなかった表示枠: " + sourceFrames[i].Name);
                        targets.Add(null);
                        continue;
                    }
                    target = NewFrame(builder, sourceFrames[i].Name, sourceFrames[i].NameE);
                    ownFrames.Add(target);
                    result.Infos.Add("追加した表示枠: " + target.Name);
                }
                for (var j = 0; j < desired[i].Count; j++)
                {
                    target.Items.Insert(j, builder.BoneNodeItem(desired[i][j]));
                }
                targets.Add(target);
            }

            // 新しい「_余ったボーン」は、並び順を合わせた後で一番下に足す
            var leftoverFrames = new List<IPXNode>();
            if (options.Exact)
            {
                foreach (var target in targets)
                {
                    if (target != null) MoveLeftovers(own, ownFrames, leftoverFrames, target, claimed, builder, result);
                }
            }

            // 元から空だった枠は対象にしない。番号がずれないよう、並び順を合わせる前に消す
            var emptied = filledBefore.Where(f => f.Items.Count == 0).ToList();
            if (options.RemoveEmptied)
            {
                ownFrames.RemoveAll(emptied.Contains);
                for (var i = 0; i < targets.Count; i++) if (emptied.Contains(targets[i])) targets[i] = null;
            }
            foreach (var frame in emptied)
            {
                if (options.RemoveEmptied) result.Infos.Add("空になったため削除した表示枠: " + frame.Name);
                else result.Warnings.Add("空になった表示枠: " + frame.Name);
            }

            if (options.AlignFrames)
            {
                // 上から順に同じ番号へ挿入する。対象外の表示枠は後ろへずれる
                ownFrames.RemoveAll(f => targets.Contains(f));
                for (var i = 0; i < targets.Count; i++)
                {
                    if (targets[i] == null) continue;
                    ownFrames.Insert(Math.Min(indices[i], ownFrames.Count), targets[i]);
                }
            }

            ownFrames.AddRange(leftoverFrames);

            own.Node.Clear();
            foreach (var frame in ownFrames) own.Node.Add(frame);

            if (rootHadItems && own.RootNode.Items.Count == 0) result.Warnings.Add("空になった表示枠: Root");
            return result;
        }

        /// <summary>同名があるとどれを指すか決められないので、照合に使う名前の重複を調べる</summary>
        private static void CheckDuplicates(IPXPmx own, IPXPmx source, List<IPXNode> sourceFrames,
            SyncOptions options, SyncResult result)
        {
            var frameNames = new HashSet<string>(sourceFrames.Select(f => f.Name), StringComparer.Ordinal);
            var boneNames = new HashSet<string>(
                sourceFrames.SelectMany(f => BonesOf(f)).Select(b => b.Name), StringComparer.Ordinal);
            AddDuplicates(result, "サンプルのボーン", source.Bone.Select(b => b.Name), boneNames);
            AddDuplicates(result, "モデルのボーン", own.Bone.Select(b => b.Name), boneNames);
            AddDuplicates(result, "サンプルの表示枠", source.Node.Select(f => f.Name), frameNames);
            if (options.Exact)
            {
                foreach (var frame in sourceFrames) frameNames.Add(frame.Name + LeftoverSuffix);
            }
            AddDuplicates(result, "モデルの表示枠", own.Node.Select(f => f.Name), frameNames);
        }

        private static void AddDuplicates(SyncResult result, string label, IEnumerable<string> names, HashSet<string> used)
        {
            foreach (var group in names.Where(used.Contains).GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() > 1))
            {
                result.Errors.Add(label + "の名前が重複しています: " + group.Key);
            }
        }

        private static void MoveLeftovers(IPXPmx own, List<IPXNode> ownFrames, List<IPXNode> leftoverFrames,
            IPXNode target, HashSet<IPXBone> claimed, IPXPmxBuilder builder, SyncResult result)
        {
            var leftovers = BonesOf(target).Where(b => !claimed.Contains(b)).Distinct().ToList();
            if (leftovers.Count == 0) return;
            RemoveBones(target, new HashSet<IPXBone>(leftovers));

            // もともと他の枠にも登録されていたボーンは、二重登録になるので追加しない
            var elsewhere = new HashSet<IPXBone>(ownFrames.Concat(leftoverFrames).SelectMany(f => BonesOf(f))
                .Concat(BonesOf(own.RootNode)).Concat(BonesOf(own.ExpressionNode)));
            leftovers.RemoveAll(elsewhere.Contains);
            if (leftovers.Count == 0) return;

            var name = target.Name + LeftoverSuffix;
            var frame = FindFrame(ownFrames, name);
            if (frame == null)
            {
                frame = NewFrame(builder, name, "");
                leftoverFrames.Add(frame);
            }
            foreach (var bone in leftovers) frame.Items.Add(builder.BoneNodeItem(bone));
            result.Infos.Add(name + " へ移したボーン: " + string.Join("、", leftovers.Select(b => b.Name)));
        }

        private static IPXNode NewFrame(IPXPmxBuilder builder, string name, string nameE)
        {
            var frame = builder.Node();
            frame.Name = name;
            frame.NameE = nameE;
            frame.Items.Clear();
            return frame;
        }

        private static IPXNode FindFrame(List<IPXNode> frames, string name)
        {
            return frames.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        }

        public static IEnumerable<IPXBone> BonesOf(IPXNode frame)
        {
            return frame.Items.Where(i => i.IsBone && i.BoneItem.Bone != null).Select(i => i.BoneItem.Bone);
        }

        private static void RemoveBones(IPXNode frame, HashSet<IPXBone> bones)
        {
            for (var i = frame.Items.Count - 1; i >= 0; i--)
            {
                var item = frame.Items[i];
                if (item.IsBone && item.BoneItem.Bone != null && bones.Contains(item.BoneItem.Bone)) frame.Items.RemoveAt(i);
            }
        }
    }
}
