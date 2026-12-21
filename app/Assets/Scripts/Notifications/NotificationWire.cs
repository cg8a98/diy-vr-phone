using System.Collections.Generic;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Reads the text the Java listener hands over. Events are split by U+001E, fields by U+001F:
    /// op, key, package, appName, title, text, postTimeMs, flags, visibility (a Remove event has only op and key).
    /// Bad records are skipped, never thrown.
    /// </summary>
    public static class NotificationWire
    {
        public const char RecordSeparator = '\u001e';
        public const char FieldSeparator = '\u001f';

        public static List<NotificationEvent> Parse(string wire)
        {
            var list = new List<NotificationEvent>();
            if (string.IsNullOrEmpty(wire)) return list;
            string[] records = wire.Split(RecordSeparator);
            for (int i = 0; i < records.Length; i++)
            {
                NotificationEvent ev;
                if (TryParseRecord(records[i], out ev)) list.Add(ev);
            }
            return list;
        }

        public static bool TryParseRecord(string record, out NotificationEvent ev)
        {
            ev = default(NotificationEvent);
            if (string.IsNullOrEmpty(record)) return false;
            string[] f = record.Split(FieldSeparator);
            if (f.Length < 2 || f[0].Length != 1 || string.IsNullOrEmpty(f[1])) return false;

            NotificationOp op;
            switch (f[0][0])
            {
                case 'P': op = NotificationOp.Post; break;
                case 'S': op = NotificationOp.Seed; break;
                case 'R': op = NotificationOp.Remove; break;
                default: return false;
            }

            var item = new NotificationItem { Key = f[1] };
            if (op != NotificationOp.Remove)
            {
                if (f.Length < 9) return false;
                item.Package = f[2];
                item.AppName = f[3];
                item.Title = f[4];
                item.Text = f[5];
                long t;
                if (long.TryParse(f[6], out t)) item.TimeMs = t;
                int flags;
                if (int.TryParse(f[7], out flags)) item.Flags = flags;
                int vis;
                item.Visibility = int.TryParse(f[8], out vis) ? vis : NotificationItem.VisibilityPrivate;
            }
            ev = new NotificationEvent { Op = op, Item = item };
            return true;
        }
    }
}
