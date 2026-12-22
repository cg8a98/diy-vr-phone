using DiyVr.Movies;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class SubtitleTests
    {
        private const string Srt =
            "1\r\n00:00:01,000 --> 00:00:03,500\r\nHello there.\r\n\r\n" +
            "2\r\n00:00:04,000 --> 00:00:06,000\r\n<i>Second</i> line\r\nwith two rows\r\n\r\n" +
            "3\r\n01:00:00,250 --> 01:00:02,000\r\n{\\an8}Much later\r\n";

        [Test]
        public void Srt_is_read_with_tags_removed()
        {
            SubtitleTrack t = SubtitleParser.Parse(Srt);
            Assert.AreEqual(3, t.Count);
            Assert.AreEqual("Second line\nwith two rows", t.TextAt(5.0));
            Assert.AreEqual("Much later", t.TextAt(3600.5));
        }

        [Test]
        public void Lines_show_between_start_and_end_only()
        {
            SubtitleTrack t = SubtitleParser.Parse(Srt);
            Assert.AreEqual(string.Empty, t.TextAt(0.5));
            Assert.AreEqual(string.Empty, t.TextAt(0.999));
            Assert.AreEqual("Hello there.", t.TextAt(1.0));
            Assert.AreEqual("Hello there.", t.TextAt(3.499));
            Assert.AreEqual(string.Empty, t.TextAt(3.5), "end is exclusive");
            Assert.AreEqual(string.Empty, t.TextAt(3.8));
            Assert.AreEqual("Second line\nwith two rows", t.TextAt(4.0));
        }

        [Test]
        public void Seeking_backwards_and_forwards_finds_the_right_line()
        {
            SubtitleTrack t = SubtitleParser.Parse(Srt);
            Assert.AreEqual("Much later", t.TextAt(3601.0));
            Assert.AreEqual("Hello there.", t.TextAt(2.0));
            Assert.AreEqual("Second line\nwith two rows", t.TextAt(5.5));
            Assert.AreEqual("Hello there.", t.TextAt(1.1));
        }

        [Test]
        public void Offset_moves_the_subtitles()
        {
            SubtitleTrack t = SubtitleParser.Parse(Srt);
            t.OffsetSeconds = 2.0; // subtitles come 2 s earlier
            Assert.AreEqual("Hello there.", t.TextAt(-0.5));
            Assert.AreEqual(string.Empty, t.TextAt(1.6));
            t.OffsetSeconds = -1.0; // later
            Assert.AreEqual(string.Empty, t.TextAt(1.5));
            Assert.AreEqual("Hello there.", t.TextAt(2.5));
        }

        [Test]
        public void Overlapping_lines_are_joined()
        {
            var t = new SubtitleTrack(new[]
            {
                new SubtitleCue { Start = 1, End = 5, Text = "long" },
                new SubtitleCue { Start = 2, End = 3, Text = "short" }
            });
            Assert.AreEqual("long\nshort", t.TextAt(2.5));
            Assert.AreEqual("long", t.TextAt(4));
        }

        [Test]
        public void WebVtt_with_header_and_short_timestamps()
        {
            string vtt = "WEBVTT\n\nNOTE comment\n\n00:01.500 --> 00:02.000 align:start\nHi\n\n00:00:03.000 --> 00:00:04.000\nBye\n";
            SubtitleTrack t = SubtitleParser.Parse(vtt);
            Assert.AreEqual(2, t.Count);
            Assert.AreEqual("Hi", t.TextAt(1.7));
            Assert.AreEqual("Bye", t.TextAt(3.2));
        }

        [Test]
        public void Empty_and_broken_input_gives_no_lines()
        {
            Assert.AreEqual(0, SubtitleParser.Parse(null).Count);
            Assert.AreEqual(0, SubtitleParser.Parse("garbage\nmore garbage").Count);
            Assert.AreEqual(string.Empty, SubtitleParser.Parse(string.Empty).TextAt(10));
        }

        [Test]
        public void Wrapping_keeps_lines_short_and_words_whole()
        {
            string wrapped = SubtitleLayout.Wrap("This is a fairly long subtitle line that needs to be broken somewhere sensible", 30);
            foreach (string line in wrapped.Split('\n')) Assert.LessOrEqual(line.Length, 30, line);
            Assert.AreEqual("This is a fairly long subtitle line that needs to be broken somewhere sensible", wrapped.Replace('\n', ' '));
            Assert.AreEqual("a\nb", SubtitleLayout.Wrap("a\nb", 30), "existing breaks are kept");
            Assert.AreEqual("Supercalifragilistic", SubtitleLayout.Wrap("Supercalifragilistic", 5));
            Assert.AreEqual(string.Empty, SubtitleLayout.Wrap(null, 10));
            Assert.AreEqual(2, SubtitleLayout.LineCount("a\nb"));
            Assert.AreEqual(0, SubtitleLayout.LineCount(string.Empty));
        }
    }
}
