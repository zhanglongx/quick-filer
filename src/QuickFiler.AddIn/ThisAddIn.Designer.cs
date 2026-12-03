// VSTO 宿主项代码（通常由设计器生成）。
#pragma warning disable 414
namespace QuickFiler.AddIn
{
    [Microsoft.VisualStudio.Tools.Applications.Runtime.StartupObject(0)]
    [System.Security.Permissions.PermissionSet(System.Security.Permissions.SecurityAction.Demand, Name = "FullTrust")]
    public sealed partial class ThisAddIn : Microsoft.Office.Tools.Outlook.OutlookAddInBase
    {
        internal Microsoft.Office.Tools.CustomTaskPaneCollection CustomTaskPanes;
        internal Microsoft.Office.Interop.Outlook.Application Application;

        [System.Diagnostics.DebuggerNonUserCode]
        public ThisAddIn(Microsoft.Office.Tools.Outlook.Factory factory, System.IServiceProvider serviceProvider)
            : base(factory, serviceProvider, "AddIn", "ThisAddIn")
        {
            Globals.Factory = factory;
        }

        [System.Diagnostics.DebuggerNonUserCode]
        protected override void Initialize()
        {
            base.Initialize();
            this.Application = this.GetHostItem<Microsoft.Office.Interop.Outlook.Application>(
                typeof(Microsoft.Office.Interop.Outlook.Application), "Application");
            Globals.ThisAddIn = this;
            System.Windows.Forms.Application.EnableVisualStyles();
            this.InitializeCachedData();
            this.InitializeControls();
            this.InitializeComponents();
            this.InitializeData();
        }

        [System.Diagnostics.DebuggerNonUserCode]
        protected override void FinishInitialization()
        {
            this.InternalStartup();
            this.OnStartup();
        }

        [System.Diagnostics.DebuggerNonUserCode]
        protected override void InitializeDataBindings()
        {
            this.BeginInitialization();
            this.BindToData();
            this.EndInitialization();
        }

        [System.Diagnostics.DebuggerNonUserCode]
        private void InitializeCachedData()
        {
            if (this.DataHost == null)
                return;
            if (this.DataHost.IsCacheInitialized)
                this.DataHost.FillCachedData(this);
        }

        [System.Diagnostics.DebuggerNonUserCode]
        private void InitializeData() { }

        [System.Diagnostics.DebuggerNonUserCode]
        private void BindToData() { }

        [System.Diagnostics.DebuggerNonUserCode]
        private void BeginInitialization()
        {
            this.BeginInit();
            this.CustomTaskPanes.BeginInit();
        }

        [System.Diagnostics.DebuggerNonUserCode]
        private void EndInitialization()
        {
            this.CustomTaskPanes.EndInit();
            this.EndInit();
        }

        [System.Diagnostics.DebuggerNonUserCode]
        private void InitializeControls()
        {
            this.CustomTaskPanes = Globals.Factory.CreateCustomTaskPaneCollection(null, null, "CustomTaskPanes", "CustomTaskPanes", this);
        }

        [System.Diagnostics.DebuggerNonUserCode]
        private void InitializeComponents() { }

        [System.Diagnostics.DebuggerNonUserCode]
        protected override void OnShutdown()
        {
            this.CustomTaskPanes.Dispose();
            base.OnShutdown();
        }
    }

    internal sealed partial class Globals
    {
        private Globals() { }

        private static ThisAddIn _ThisAddIn;
        private static Microsoft.Office.Tools.Outlook.Factory _factory;

        internal static ThisAddIn ThisAddIn
        {
            get { return _ThisAddIn; }
            set
            {
                if (_ThisAddIn == null)
                    _ThisAddIn = value;
                else
                    throw new System.NotSupportedException();
            }
        }

        internal static Microsoft.Office.Tools.Outlook.Factory Factory
        {
            get { return _factory; }
            set
            {
                if (_factory == null)
                    _factory = value;
                else
                    throw new System.NotSupportedException();
            }
        }
    }
}
