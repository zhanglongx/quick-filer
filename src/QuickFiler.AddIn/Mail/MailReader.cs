using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using QuickFiler.Core;
using Outlook = Microsoft.Office.Interop.Outlook;

namespace QuickFiler.AddIn.Mail
{
    /// <summary>从 Outlook 对象中读取邮件与附件信息。</summary>
    static class MailReader
    {
        const string PropContentId = "http://schemas.microsoft.com/mapi/proptag/0x3712001F";

        /// <summary>主窗口当前选中的邮件（可多封）。</summary>
        public static List<AttachmentItem> FromSelection(Outlook.Selection selection)
        {
            var mails = new List<Outlook.MailItem>();
            if (selection != null)
            {
                for (int i = 1; i <= selection.Count; i++)
                {
                    if (selection[i] is Outlook.MailItem m)
                        mails.Add(m);
                }
            }
            return FromMails(mails, null);
        }

        /// <summary>附件右键菜单：读取所属邮件的全部附件，只勾选被选中的附件。</summary>
        public static List<AttachmentItem> FromAttachmentSelection(Outlook.AttachmentSelection selection)
        {
            var mails = new List<Outlook.MailItem>();
            var picked = new HashSet<string>();
            for (int i = 1; i <= selection.Count; i++)
            {
                var a = selection[i];
                if (a.Parent is Outlook.MailItem m)
                {
                    if (!mails.Exists(x => x.EntryID == m.EntryID))
                        mails.Add(m);
                    picked.Add(m.EntryID + "|" + a.Index);
                }
            }
            return FromMails(mails, picked);
        }

        public static List<AttachmentItem> FromMails(IEnumerable<Outlook.MailItem> mails, HashSet<string> picked)
        {
            var result = new List<AttachmentItem>();
            foreach (var m in mails)
            {
                var attachments = m.Attachments;
                if (attachments.Count == 0)
                    continue;
                var key = m.EntryID;
                var subject = m.Subject ?? "";
                var sender = SenderAddress(m);
                var conv = SafeGet(() => m.ConversationID);
                var time = SafeGet(() => m.ReceivedTime, DateTime.Now).ToUniversalTime();
                for (int i = 1; i <= attachments.Count; i++)
                {
                    var a = attachments[i];
                    if (a.Type != Outlook.OlAttachmentType.olByValue && a.Type != Outlook.OlAttachmentType.olEmbeddeditem)
                        continue;
                    var name = AttachmentFileName(a);
                    var inline = IsInline(a);
                    result.Add(new AttachmentItem
                    {
                        Attachment = a,
                        FileName = FileNaming.Sanitize(name),
                        OriginalName = name,
                        Size = SafeGet(() => a.Size),
                        IsInline = inline,
                        Checked = picked == null ? !inline : picked.Contains(key + "|" + a.Index),
                        MailKey = key,
                        Subject = subject,
                        Sender = sender,
                        ConversationId = conv,
                        TimeUtc = time,
                    });
                }
            }
            return result;
        }

        public static string AttachmentFileName(Outlook.Attachment a)
        {
            var name = SafeGet(() => a.FileName);
            if (string.IsNullOrEmpty(name))
                name = SafeGet(() => a.DisplayName);
            name = name ?? "";
            if (a.Type == Outlook.OlAttachmentType.olEmbeddeditem && !name.EndsWith(".msg", StringComparison.OrdinalIgnoreCase))
                name += ".msg";
            return name;
        }

        static bool IsInline(Outlook.Attachment a)
        {
            try
            {
                var cid = a.PropertyAccessor.GetProperty(PropContentId) as string;
                return !string.IsNullOrEmpty(cid);
            }
            catch (COMException)
            {
                // 属性不存在
                return false;
            }
        }

        /// <summary>发件人地址，统一为小写 SMTP；Exchange 地址无法解析时退化为显示名。</summary>
        public static string SenderAddress(Outlook.MailItem m)
        {
            string addr = null;
            try
            {
                if (m.SenderEmailType == "EX")
                    addr = m.Sender?.GetExchangeUser()?.PrimarySmtpAddress;
                if (string.IsNullOrEmpty(addr))
                    addr = m.SenderEmailAddress;
                if (string.IsNullOrEmpty(addr) || addr.StartsWith("/"))
                    addr = m.SenderName;
            }
            catch (COMException)
            {
                addr = SafeGet(() => m.SenderName);
            }
            return (addr ?? "").Trim().ToLowerInvariant();
        }

        /// <summary>收件人地址（用于已发送邮件），规则同发件人。</summary>
        public static string RecipientAddress(Outlook.Recipient r)
        {
            string addr = null;
            try
            {
                var entry = r.AddressEntry;
                if (entry != null && entry.Type == "EX")
                    addr = entry.GetExchangeUser()?.PrimarySmtpAddress;
                if (string.IsNullOrEmpty(addr))
                    addr = r.Address;
                if (string.IsNullOrEmpty(addr) || addr.StartsWith("/"))
                    addr = r.Name;
            }
            catch (COMException)
            {
                addr = SafeGet(() => r.Name);
            }
            return (addr ?? "").Trim().ToLowerInvariant();
        }

        public static T SafeGet<T>(Func<T> get, T fallback = default(T))
        {
            try
            {
                return get();
            }
            catch (COMException)
            {
                return fallback;
            }
        }
    }
}
