using System;
using System.Collections.Generic;
using System.Globalization;
using DiyVr.Notifications;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>One notification as the home space panel shows it.</summary>
    public struct NotificationRow
    {
        public string Header;
        public string Body;
    }

    /// <summary>The words on the two panels. Pure, so it is tested. Nothing here is saved or logged.</summary>
    public static class HomeSpaceText
    {
        public const string StartShizukuLine = "Start Shizuku to bring back your app windows";
        public const string PermissionLine = "Press Apps to allow Shizuku, then Bring back";
        public const string NoNotifications = "No notifications";
        public const int LineChars = 34;

        private static readonly CultureInfo English = CultureInfo.InvariantCulture;

        public static string Clock(DateTime now) { return now.ToString("HH:mm", English); }

        public static string Date(DateTime now) { return now.ToString("dddd d MMMM", English); }

        /// <summary><paramref name="level"/> is 0..1, or negative when the phone does not say.</summary>
        public static string Battery(float level, BatteryStatus status)
        {
            if (level < 0f) return "Battery: not known";
            string text = "Battery " + Mathf.Clamp(Mathf.RoundToInt(level * 100f), 0, 100) + "%";
            if (status == BatteryStatus.Charging) return text + ", charging";
            if (status == BatteryStatus.Full) return text + ", full";
            return text;
        }

        /// <summary>One line saying why there is no list, or null when notifications can be shown.</summary>
        public static string Problem(bool supported, bool enabled, bool available)
        {
            if (!supported) return "Notifications only work on the phone";
            if (!enabled) return "Phone notifications are switched off";
            return available ? null : "Notification access is off (home menu)";
        }

        /// <summary>The newest <paramref name="max"/> entries. With <paramref name="hideText"/> only the app name is shown.</summary>
        public static List<NotificationRow> Rows(IReadOnlyList<NotificationItem> history, bool hideText, int max, TimeZoneInfo zone)
        {
            var rows = new List<NotificationRow>();
            if (history == null) return rows;
            for (int i = 0; i < history.Count && rows.Count < max; i++)
            {
                NotificationItem item = history[i];
                if (item == null) continue;
                DateTime utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Math.Max(0L, item.TimeMs));
                string time = TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("HH:mm", English);
                string app = NotificationText.Truncate(string.IsNullOrEmpty(item.AppName) ? "Phone" : item.AppName, LineChars - 7);
                string body = string.Empty;
                if (!hideText && !item.Hidden)
                {
                    body = string.IsNullOrEmpty(item.Title) ? item.Text
                        : string.IsNullOrEmpty(item.Text) ? item.Title : item.Title + ": " + item.Text;
                    body = NotificationText.Truncate(body, LineChars);
                }
                rows.Add(new NotificationRow { Header = time + "  " + app, Body = body.Length > 0 ? body : "New notification" });
            }
            return rows;
        }
    }
}
