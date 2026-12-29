using System.Collections.Generic;
using System.Reflection;
using PEPlugin.Pmx;

// PMXEditorのファイルは再配布できないので、GitHub Actionsでは代わりにこれをPEPlugin.dllとしてビルドする。
// このプラグインが使うものだけを、名前と型を本物に合わせて自作している。test-stub.ps1から使う。
// 名前・型・アセンブリの版が本物と違うと、ビルドは通ってもPMXEditorで動かないdllになる
[assembly: AssemblyVersion("0.0.8.9")]

namespace PEPlugin
{
    public interface IPEPluginOption { }

    public class PEPluginOption : IPEPluginOption
    {
        public PEPluginOption(bool bootup, bool registerMenu, string registerMenuText) { }
    }

    public abstract class PEPluginClass
    {
        protected PEPluginOption m_option;
        public virtual string Name { get { return ""; } }
        public virtual string Version { get { return ""; } }
        public virtual string Description { get { return ""; } }
        public virtual IPEPluginOption Option { get { return m_option; } }
        public virtual void Run(IPERunArgs args) { }
    }

    public interface IPERunArgs { IPEPluginHost Host { get; } }

    public interface IPEPluginHost { IPEConnector Connector { get; } }

    public interface IPEConnector
    {
        IPXPmxConnector Pmx { get; }
        Form.IPEFormConnector Form { get; }
    }

    public static class PEStaticBuilder
    {
        public static IPXPmxBuilder Pmx { get { return new StubBuilder(); } }
    }

    public interface IPXPmxBuilder
    {
        IPXPmx Pmx();
        IPXBone Bone();
        IPXMorph Morph();
        IPXNode Node();
        IPXBoneNodeItem BoneNodeItem(IPXBone bone);
        IPXMorphNodeItem MorphNodeItem(IPXMorph morph);
    }
}

namespace PEPlugin.Form
{
    public interface IPEFormConnector { void UpdateList(Pmd.UpdateObject target); }
}

namespace PEPlugin.Pmd
{
    // 値はビルドしたdllに埋め込まれるので、本物と同じにする
    public enum UpdateObject { Node = 15 }
}

namespace PEPlugin.Pmx
{
    public interface IPXPmxConnector
    {
        string CurrentPath { get; }
        IPXPmx GetCurrentState();
        void Update(IPXPmx pmx);
    }

    public interface IPXModelInfo { string ModelName { get; set; } }

    public interface IPXVertex { }

    public interface IPXBone { string Name { get; set; } string NameE { get; set; } }

    public interface IPXMorph { string Name { get; set; } }

    public interface IPXNodeItem
    {
        bool IsBone { get; }
        IPXBoneNodeItem BoneItem { get; }
        IPXMorphNodeItem MorphItem { get; }
    }

    public interface IPXBoneNodeItem : IPXNodeItem { IPXBone Bone { get; set; } }

    public interface IPXMorphNodeItem : IPXNodeItem { IPXMorph Morph { get; set; } }

    public interface IPXNode
    {
        string Name { get; set; }
        string NameE { get; set; }
        IList<IPXNodeItem> Items { get; }
    }

    public interface IPXPmx
    {
        IPXModelInfo ModelInfo { get; }
        IList<IPXVertex> Vertex { get; }
        IList<IPXBone> Bone { get; }
        IList<IPXMorph> Morph { get; }
        IList<IPXNode> Node { get; }
        IPXNode RootNode { get; }
        IPXNode ExpressionNode { get; }
        void FromFile(string path);
    }

    public class StubBuilder : IPXPmxBuilder
    {
        public IPXPmx Pmx() { return new StubPmx(); }
        public IPXBone Bone() { return new StubBone(); }
        public IPXMorph Morph() { return new StubMorph(); }
        public IPXNode Node() { return new StubNode(); }
        public IPXBoneNodeItem BoneNodeItem(IPXBone bone) { return new StubBoneItem { Bone = bone }; }
        public IPXMorphNodeItem MorphNodeItem(IPXMorph morph) { return new StubMorphItem { Morph = morph }; }

        class StubPmx : IPXPmx
        {
            public IPXModelInfo ModelInfo { get; private set; }
            public IList<IPXVertex> Vertex { get; private set; }
            public IList<IPXBone> Bone { get; private set; }
            public IList<IPXMorph> Morph { get; private set; }
            public IList<IPXNode> Node { get; private set; }
            public IPXNode RootNode { get; private set; }
            public IPXNode ExpressionNode { get; private set; }

            public void FromFile(string path) { throw new System.NotSupportedException(); }

            public StubPmx()
            {
                ModelInfo = new StubModelInfo { ModelName = "" };
                Vertex = new List<IPXVertex>();
                Bone = new List<IPXBone>();
                Morph = new List<IPXMorph>();
                Node = new List<IPXNode>();
                RootNode = new StubNode();
                ExpressionNode = new StubNode();
            }
        }

        class StubModelInfo : IPXModelInfo { public string ModelName { get; set; } }

        class StubBone : IPXBone
        {
            public string Name { get; set; }
            public string NameE { get; set; }
            public StubBone() { Name = NameE = ""; }
        }

        class StubMorph : IPXMorph { public string Name { get; set; } }

        class StubNode : IPXNode
        {
            public string Name { get; set; }
            public string NameE { get; set; }
            public IList<IPXNodeItem> Items { get; private set; }
            public StubNode() { Name = NameE = ""; Items = new List<IPXNodeItem>(); }
        }

        class StubBoneItem : IPXBoneNodeItem
        {
            public IPXBone Bone { get; set; }
            public bool IsBone { get { return true; } }
            public IPXBoneNodeItem BoneItem { get { return this; } }
            public IPXMorphNodeItem MorphItem { get { return null; } }
        }

        class StubMorphItem : IPXMorphNodeItem
        {
            public IPXMorph Morph { get; set; }
            public bool IsBone { get { return false; } }
            public IPXBoneNodeItem BoneItem { get { return null; } }
            public IPXMorphNodeItem MorphItem { get { return this; } }
        }
    }
}
