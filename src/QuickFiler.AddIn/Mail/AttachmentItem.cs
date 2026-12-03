using System;
using Outlook = Microsoft.Office.Interop.Outlook;

namespace QuickFiler.AddIn.Mail
{
    /// <summary>待保存的一个附件，及其所属邮件的元数据。</summary>
    sealed class AttachmentItem
    {
        public Outlook.Attachment Attachment;
        /// <summary>保存用的文件名（可在对话框中修改）。</summary>
        public string FileName;
        public string OriginalName;
        public int Size;
        /// <summary>正文内嵌图片等（带 Content-ID），默认不勾选。</summary>
        public bool IsInline;
        public bool Checked;

        /// <summary>同一封邮件的附件共享同一个键，用于分组显示。</summary>
        public string MailKey;
        public string Subject;
        public string Sender;
        public string ConversationId;
        public DateTime TimeUtc;

        /// <summary>单独指定的保存目录；为空时保存到对话框中选中的目录。</summary>
        public string TargetDir;
    }
}
