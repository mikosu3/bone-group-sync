using System;
using System.Reflection;
using System.Windows.Forms;
using PEPlugin;

[assembly: AssemblyTitle("BoneGroupSync")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace BoneGroupSync
{
    public class Plugin : PEPluginClass
    {
        public const string MenuText = "表示枠の並び順をコピー";

        public Plugin()
        {
            m_option = new PEPluginOption(false, true, MenuText);
        }

        public override string Name { get { return "BoneGroupSync"; } }
        public override string Version { get { return "1.0.0"; } }
        public override string Description { get { return "表示枠と表示枠内のボーンの並び順を他のモデルからコピーする"; } }

        public override void Run(IPERunArgs args)
        {
            // 例外が外へ漏れるとPMXEditorごと落ちることがある
            try
            {
                using (var form = new SyncForm(args.Host.Connector)) form.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), MenuText, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
