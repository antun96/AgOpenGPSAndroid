using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>
    /// Turns the simple Markdown of the user guide (docs/user-guide.*.md) into the small HTML subset
    /// Android's Html.FromHtml shows: headings, bullet and numbered lines, bold, italic, code.
    /// The guide in the repository and the help screen thereby share one text.
    /// </summary>
    public static class HelpText
    {
        private static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");
        private static readonly Regex Italic = new Regex(@"(?<![\*\w])\*(?!\s)(.+?)(?<!\s)\*(?![\*\w])");
        private static readonly Regex Code = new Regex(@"`([^`]+)`");
        private static readonly Regex Numbered = new Regex(@"^(\d+)\.\s+(.*)$");
        private static readonly Regex Image = new Regex(@"^!\[(.*?)\]\(([\w.\-]+)\)$");

        /// <summary>A chapter of the guide: its title and its text (from one "## " heading to the next).</summary>
        public sealed class Chapter
        {
            public string Title;
            public string Markdown;
        }

        /// <summary>
        /// The guide split at its "## " headings. The text before the first one (the title and the
        /// introduction) is the first chapter, named after the "# " title.
        /// </summary>
        public static List<Chapter> Chapters(string markdown)
        {
            var chapters = new List<Chapter>();
            var current = new Chapter { Title = "", Markdown = "" };
            var sb = new StringBuilder();
            foreach (string raw in (markdown ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string t = raw.TrimStart();
                if (t.StartsWith("## "))
                {
                    current.Markdown = sb.ToString();
                    if (current.Markdown.Trim().Length > 0) chapters.Add(current);
                    current = new Chapter { Title = t.Substring(3).Trim() };
                    sb.Clear();
                }
                else if (t.StartsWith("# ") && current.Title.Length == 0)
                {
                    current.Title = t.Substring(2).Trim();
                }
                sb.Append(raw).Append('\n');
            }
            current.Markdown = sb.ToString();
            if (current.Markdown.Trim().Length > 0) chapters.Add(current);
            return chapters;
        }

        public static string MarkdownToHtml(string markdown)
        {
            var html = new StringBuilder();
            string[] lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');
            bool lastWasText = false; // a blank line after text is a paragraph break...
            for (int li = 0; li < lines.Length; li++)
            {
                string line = lines[li].TrimEnd();
                if (line.Length == 0)
                {
                    // ...but not after or before a heading: headings bring their own space.
                    if (lastWasText && !NextIsHeading(lines, li)) html.Append("<br>");
                    lastWasText = false;
                    continue;
                }
                lastWasText = !line.TrimStart().StartsWith("#");

                int indent = line.Length - line.TrimStart().Length;
                string t = line.TrimStart();

                if (Image.Match(t) is Match img && img.Success)
                {
                    // A picture on its own line: ![caption](file.png), drawn by the screen; the caption below it.
                    html.Append("<img src=\"").Append(WebUtility.HtmlEncode(img.Groups[2].Value)).Append("\"><br>");
                    if (img.Groups[1].Value.Length > 0) html.Append("<i>").Append(Inline(img.Groups[1].Value)).Append("</i><br>");
                    lastWasText = true;
                }
                else if (t.StartsWith("### ")) html.Append("<h4>").Append(Inline(t.Substring(4))).Append("</h4>");
                else if (t.StartsWith("## ")) html.Append("<h3>").Append(Inline(t.Substring(3))).Append("</h3>");
                else if (t.StartsWith("# ")) html.Append("<h2>").Append(Inline(t.Substring(2))).Append("</h2>");
                else if (t.StartsWith("- ") || t.StartsWith("* "))
                {
                    // Nested bullets (indented) get a smaller mark and extra space in front.
                    html.Append(indent >= 2 ? "&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;◦ " : "&nbsp;&nbsp;• ")
                        .Append(Inline(t.Substring(2))).Append("<br>");
                }
                else if (Numbered.Match(t) is Match m && m.Success)
                {
                    html.Append("&nbsp;&nbsp;").Append(m.Groups[1].Value).Append(".&nbsp;").Append(Inline(m.Groups[2].Value)).Append("<br>");
                }
                else
                {
                    html.Append(Inline(t)).Append("<br>");
                }
            }
            return html.ToString();
        }

        private static bool NextIsHeading(string[] lines, int from)
        {
            for (int i = from + 1; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length > 0) return t.StartsWith("#");
            }
            return true; // end of text: no break needed
        }

        private static string Inline(string text)
        {
            string s = WebUtility.HtmlEncode(text);
            s = Code.Replace(s, "<tt>$1</tt>");
            s = Bold.Replace(s, "<b>$1</b>");
            s = Italic.Replace(s, "<i>$1</i>");
            return s;
        }
    }
}
