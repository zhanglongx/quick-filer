using System.IO;
using System.Runtime.InteropServices;
using Office = Microsoft.Office.Core;

namespace QuickFiler.AddIn
{
    /// <summary>功能区与右键菜单（Ribbon XML）。</summary>
    [ComVisible(true)]
    public class Ribbon : Office.IRibbonExtensibility
    {
        public string GetCustomUI(string ribbonId)
        {
            switch (ribbonId)
            {
                case "Microsoft.Outlook.Explorer":
                    return ReadResource("RibbonExplorer.xml");
                case "Microsoft.Outlook.Mail.Read":
                    return ReadResource("RibbonRead.xml");
                default:
                    return null;
            }
        }

        public void OnRibbonLoad(Office.IRibbonUI ribbon)
        {
        }

        public void OnSave(Office.IRibbonControl control)
        {
            Globals.ThisAddIn.SaveFromContext((object)control.Context);
        }

        public void OnSettings(Office.IRibbonControl control)
        {
            Globals.ThisAddIn.ShowSettings();
        }

        static string ReadResource(string name)
        {
            var asm = typeof(Ribbon).Assembly;
            using (var s = asm.GetManifestResourceStream(typeof(Ribbon).Namespace + "." + name))
            using (var r = new StreamReader(s))
                return r.ReadToEnd();
        }
    }
}
