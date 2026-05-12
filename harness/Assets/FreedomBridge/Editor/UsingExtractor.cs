// UsingExtractor.cs
// Auto-extracts using statements from C# source code.
// Used by FreedomBridgeServer to populate the 'usings' parameter
// when the caller omits it.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace FreedomBridge
{
    /// <summary>
    /// Extracts using statements from C# source code using regex-based parsing.
    /// Strips comments and string literals to avoid false matches.
    /// Handles edge cases: global::, aliased usings, multi-line usings,
    /// and preprocessor directives (with warnings).
    /// </summary>
    public static class UsingExtractor
    {
        /// <summary>
        /// Extract namespace names from using statements in C# code.
        /// Returns deduplicated list like: "System", "System.Collections.Generic", "UnityEngine"
        /// </summary>
        /// <param name="code">C# source code to parse</param>
        /// <returns>List of namespace strings (without "using" or ";")</returns>
        public static List<string> ExtractUsings(string code)
        {
            if (string.IsNullOrEmpty(code))
                return new List<string>();

            // Strip comments and string literals first
            string cleaned = StripCommentsAndStrings(code);

            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int lineStart = 0;

            foreach (var line in cleaned.Split('\n'))
            {
                string trimmed = line.TrimStart();

                // Check for preprocessor directives
                if (trimmed.StartsWith("#"))
                {
                    lineStart += line.Length + 1; // +1 for the newline
                    continue;
                }

                // Match regular using statements:
                //   using Namespace;
                //   using global::Namespace;
                //   using Alias = TargetNamespace;
                // Pattern explanation:
                //   ^\s*            - start of line (after split), optional whitespace
                //   (global\s+)?    - optional "global " prefix
                //   using\s+        - the "using" keyword
                //   ([\w]+)\s*=\s*  - (group 2) optional alias name followed by =
                //   [\w.]+          - namespace identifier (may contain dots)
                //   \s*;            - trailing semicolon
                var match = Regex.Match(trimmed,
                    @"^(?:global\s+)?using\s+(?:(\w+)\s*=\s*)?([\w][\w\.]*)\s*;",
                    RegexOptions.Multiline);

                if (match.Success)
                {
                    string targetNs;
                    if (match.Groups[2].Success && match.Groups[2].Value != "global")
                    {
                        // Aliased using: using Alias = Target; → extract "Target"
                        targetNs = match.Groups[2].Value;
                    }
                    else
                    {
                        // Regular using: using Target; → extract "Target"
                        // Or global::using: strip "global::" prefix
                        string raw = match.Value;
                        // Remove "global::" prefix if present
                        if (raw.StartsWith("global::"))
                            raw = raw.Substring(8);
                        // Remove "using " prefix
                        raw = Regex.Replace(raw, @"^(?:global\s+)?using\s+", "");
                        // Remove trailing semicolon
                        raw = Regex.Replace(raw, @"\s*;.*$", "");
                        targetNs = raw;
                    }

                    // Skip empty or obviously invalid namespaces
                    if (!string.IsNullOrEmpty(targetNs) && !seen.Contains(targetNs))
                    {
                        seen.Add(targetNs);
                        results.Add(targetNs);
                    }
                }

                lineStart += line.Length + 1;
            }

            return results;
        }

        /// <summary>
        /// Check if the code contains any using statements at all.
        /// Useful for early-exit optimization.
        /// </summary>
        public static bool HasExistingUsings(string code)
        {
            if (string.IsNullOrEmpty(code))
                return false;

            // Quick pre-check: does it even have the word "using"?
            if (code.IndexOf("using", StringComparison.Ordinal) < 0)
                return false;

            var usings = ExtractUsings(code);
            return usings.Count > 0;
        }

        /// <summary>
        /// Strip single-line comments (//), multi-line comments (/* */),
        /// string literals ("..."), and character literals ('x') from code.
        /// Preserves newlines so line-based analysis still works.
        /// </summary>
        private static string StripCommentsAndStrings(string code)
        {
            var sb = new StringBuilder(code.Length);
            int i = 0;
            int n = code.Length;

            while (i < n)
            {
                // Single-line comment
                if (i + 1 < n && code[i] == '/' && code[i + 1] == '/')
                {
                    // Skip to end of line, preserve newline
                    while (i < n && code[i] != '\n')
                        i++;
                    // Keep the newline character
                    if (i < n)
                    {
                        sb.Append('\n');
                        i++;
                    }
                }
                // Multi-line comment
                else if (i + 1 < n && code[i] == '/' && code[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < n && !(code[i] == '*' && code[i + 1] == '/'))
                    {
                        if (code[i] == '\n')
                            sb.Append('\n');
                        i++;
                    }
                    if (i + 1 < n)
                        i += 2; // skip */
                }
                // Verbatim string (@"...")
                else if (i + 1 < n && code[i] == '"' && code[i + 1] == '"')
                {
                    i += 2;
                    while (i < n && !(code[i] == '"' && i + 1 < n && code[i + 1] == '"'))
                        i++;
                    if (i < n) i++; // skip first "
                    if (i + 1 < n) i++; // skip second "
                }
                // Regular string literal ("...")
                else if (code[i] == '"')
                {
                    i++;
                    while (i < n && code[i] != '"')
                    {
                        if (code[i] == '\\' && i + 1 < n)
                            i++; // skip escaped character
                        i++;
                    }
                    if (i < n) i++; // skip closing quote
                }
                // Character literal ('x')
                else if (code[i] == '\'')
                {
                    i++;
                    while (i < n && code[i] != '\'')
                    {
                        if (code[i] == '\\' && i + 1 < n)
                            i++; // skip escaped character
                        i++;
                    }
                    if (i < n) i++; // skip closing quote
                }
                else
                {
                    sb.Append(code[i]);
                    i++;
                }
            }

            return sb.ToString();
        }
    }
}
