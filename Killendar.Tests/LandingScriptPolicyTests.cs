using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Killendar.Tests
{
    // KD-SEC-09: the landing site runs only the scripts it ships. Inline scripts are allowed by
    // hash, never by 'unsafe-inline', and the analytics script is pinned by integrity.
    public sealed class LandingScriptPolicyTests
    {
        private static readonly Regex InlineScript = new(@"<script>(.*?)</script>", RegexOptions.Singleline);

        [Fact]
        public void ScriptPolicyDoesNotAllowUnsafeInline()
            => Assert.DoesNotContain("'unsafe-inline'", ScriptSrc());

        [Fact]
        public void EveryInlineScriptIsAllowedByItsHash()
        {
            string policy = ScriptSrc();
            var missing = Pages()
                .SelectMany(page => InlineScript.Matches(File.ReadAllText(page)).Cast<Match>()
                    .Select(m => (Page: Path.GetFileName(page), Hash: Hash(m.Groups[1].Value))))
                .Where(s => !policy.Contains("'" + s.Hash + "'"))
                .Select(s => s.Page + " needs " + s.Hash)
                .ToList();
            Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
        }

        [Fact]
        public void AnalyticsScriptIsPinnedByIntegrity()
        {
            foreach (string page in Pages())
                foreach (Match tag in Regex.Matches(File.ReadAllText(page), @"<script[^>]*koya\.thekiller\.net[^>]*>"))
                {
                    Assert.Matches(@"\sintegrity=""sha384-[A-Za-z0-9+/=]+""", tag.Value);
                    Assert.Contains("crossorigin=\"anonymous\"", tag.Value);
                }
        }

        // Git stores the pages with LF and the site is deployed from git, so hash what is
        // served, not a Windows checkout's CRLF copy.
        private static string Hash(string script)
        {
            script = script.Replace("\r\n", "\n");
            using var sha = SHA256.Create();
            return "sha256-" + Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(script)));
        }

        private static string ScriptSrc()
        {
            string headers = File.ReadAllText(Path.Combine(Landing(), "_headers"));
            var match = Regex.Match(headers, @"script-src ([^;]*);");
            Assert.True(match.Success, "_headers has no script-src directive.");
            return match.Groups[1].Value;
        }

        private static string[] Pages() => Directory.GetFiles(Landing(), "*.html");

        private static string Landing([System.Runtime.CompilerServices.CallerFilePath] string source = "")
        {
            string landing = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(source))!, "killendar-landing");
            if (!Directory.Exists(landing)) throw new InvalidOperationException("killendar-landing was not found beside the test project.");
            return landing;
        }
    }
}
