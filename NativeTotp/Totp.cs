// SPDX-License-Identifier: MIT
using System;
using System.Globalization;
using System.Security.Cryptography;
using KeePassLib;
using KeePassLib.Security;

namespace NativeTotp
{
    // Read native entry fields directly, without evaluating placeholders.
    internal static class Totp
    {
        private static readonly string[] Names = {
            "TimeOtp-Secret", "TimeOtp-Secret-Hex",
            "TimeOtp-Secret-Base32", "TimeOtp-Secret-Base64"
        };

        internal static long Now()
        {
            return (DateTime.UtcNow.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond;
        }

        internal static bool HasSecret(PwEntry entry)
        {
            if (entry == null) return false;
            foreach (string name in Names)
            {
                ProtectedString field = entry.Strings.Get(name);
                if (field != null && !field.IsEmpty) return true;
            }
            return false;
        }

        // Use the same UTC timestamp for the code and the countdown.
        internal static string Render(PwEntry entry, long seconds, bool withTime)
        {
            if (seconds < 0) return "";
            return WithKey<string>(entry, delegate(byte[] key, string algorithm, uint digits, uint period) {
                string code = Compute(key, algorithm, seconds / period, (int)digits);
                if (code.Length == 0 || !withTime) return code;
                long left = period - (seconds % period);
                return code + " (" + left.ToString(CultureInfo.InvariantCulture) + " s)";
            }) ?? "";
        }

        // Keep the key and the full URI in buffers that can be cleared.
        private delegate T Reader<T>(byte[] key, string algorithm, uint digits, uint period) where T : class;

        private static T WithKey<T>(PwEntry entry, Reader<T> use) where T : class
        {
            if (entry == null) return null;
            ProtectedString secret = null;
            int format = -1;
            for (int i = 0; i < Names.Length; ++i)
            {
                ProtectedString field = entry.Strings.Get(Names[i]);
                if (field == null || field.IsEmpty) continue;
                if (secret != null) return null; // Multiple secrets make the entry ambiguous.
                secret = field;
                format = i;
            }
            if (secret == null) return null;

            uint digits, period;
            if (!Number(entry.Strings.Get("TimeOtp-Length"), 6, out digits) || digits > 8 ||
                !Number(entry.Strings.Get("TimeOtp-Period"), 30, out period)) return null;
            ProtectedString param = entry.Strings.Get("TimeOtp-Algorithm");
            string algorithm = (param == null || param.IsEmpty) ? "HMAC-SHA-1" : Parameter(param);

            byte[] key = null;
            try
            {
                key = Decode(secret, format);
                if (key == null || key.Length == 0) return null;
                if (algorithm != "HMAC-SHA-1" && algorithm != "HMAC-SHA-256" &&
                    algorithm != "HMAC-SHA-512") return null;
                return use(key, algorithm, digits, period);
            }
            catch (FormatException) { return null; }
            catch (CryptographicException) { return null; }
            catch (InvalidOperationException) { return null; }
            finally { Clear(key); }
        }

        // ReadString can cache a plaintext copy inside the ProtectedString.
        private static string Parameter(ProtectedString field)
        {
            char[] chars = field.ReadChars();
            try { return new string(chars); }
            finally { Clear(chars); }
        }

        private static bool Number(ProtectedString field, uint fallback, out uint value)
        {
            value = fallback;
            if (field == null || field.IsEmpty) return true;
            return uint.TryParse(Parameter(field), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) && value != 0;
        }

        private static void Clear(Array a)
        {
            if (a != null) Array.Clear(a, 0, a.Length);
        }

        // Use short-lived buffers for key material.
        private static byte[] Decode(ProtectedString secret, int format)
        {
            if (format == 0) return secret.ReadUtf8();
            char[] text = secret.ReadChars();
            byte[] result = null;
            try
            {
                if (format == 3) return Convert.FromBase64CharArray(text, 0, text.Length);
                int n = text.Length, width = (format == 1) ? 4 : 5;
                if (width == 5)
                {
                    while (n > 0 && text[n - 1] == '=') --n;
                    int r = n % 8;
                    if (r == 1 || r == 3 || r == 6) return null;
                    if (n != text.Length && (text.Length - n != (8 - r) % 8)) return null;
                }
                else if (n % 2 != 0) return null;
                result = new byte[(int)((long)n * width / 8)];
                int bits = 0, buffer = 0, pos = 0;
                for (int i = 0; i < n; ++i)
                {
                    int c = text[i];
                    if (c >= 'a' && c <= 'z') c -= 32;
                    int v;
                    if (width == 4 && c >= '0' && c <= '9') v = c - '0';
                    else if (width == 4 && c >= 'A' && c <= 'F') v = c - 'A' + 10;
                    else if (width == 5 && c >= 'A' && c <= 'Z') v = c - 'A';
                    else if (width == 5 && c >= '2' && c <= '7') v = c - '2' + 26;
                    else return null;
                    buffer = (buffer << width) | v;
                    bits += width;
                    if (bits >= 8)
                    {
                        bits -= 8;
                        result[pos++] = (byte)(buffer >> bits);
                        buffer &= (1 << bits) - 1;
                    }
                }
                byte[] key = result;
                result = null; // The caller clears the key.
                return key;
            }
            finally { Clear(text); Clear(result); }
        }

        // Read the title and user name only when the user requests a QR code.
        // Treat field references and other KeePass placeholders as literal text.
        private static string Label(PwEntry entry, string name, string fallback)
        {
            ProtectedString value = entry.Strings.Get(name);
            if (value == null || value.IsEmpty) return fallback;
            string label = Parameter(value).Trim();
            if (label.Length == 0) return fallback;
            if (label.Length > 256) label = label.Substring(0, char.IsHighSurrogate(label[255]) ? 255 : 256);
            return Uri.EscapeDataString(label.Replace(':', '-').Replace('\n',' ').Replace('\r',' '));
        }

        internal static bool[,] Transfer(PwEntry entry)
        {
            return WithKey<bool[,]>(entry, delegate(byte[] key, string algorithm, uint digits, uint period) {
                if (key.Length > 1450) return null;
                string issuer = Label(entry, PwDefs.TitleField, "KeePass");
                string account = Label(entry, PwDefs.UserNameField, "TOTP");
                string hash = algorithm.Substring(5).Replace("-", "");
                string prefix = "otpauth://totp/" + issuer + ":" + account + "?secret=";
                string suffix = "&issuer=" + issuer + "&algorithm=" + hash +
                    "&digits=" + digits.ToString(CultureInfo.InvariantCulture) +
                    "&period=" + period.ToString(CultureInfo.InvariantCulture);
                int count = prefix.Length + (key.Length * 8 + 4) / 5 + suffix.Length;
                if (count > QrSymbol.MaxBytes) return null;
                byte[] uri = new byte[count];
                try
                {
                    int pos = 0;
                    foreach (char c in prefix) uri[pos++] = (byte)c;
                    const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
                    int buffer = 0, bits = 0;
                    foreach (byte b in key)
                    {
                        buffer = (buffer << 8) | b;
                        bits += 8;
                        while (bits >= 5)
                        {
                            bits -= 5;
                            uri[pos++] = (byte)alphabet[(buffer >> bits) & 31];
                        }
                        buffer &= (1 << bits) - 1;
                    }
                    if (bits != 0) uri[pos++] = (byte)alphabet[buffer << (5 - bits)];
                    foreach (char c in suffix) uri[pos++] = (byte)c;
                    return QrSymbol.Encode(uri);
                }
                finally { Clear(uri); }
            });
        }

        // RFC 6238 with dynamic truncation as specified in RFC 4226.
        private static string Compute(byte[] key, string algorithm, long counter, int digits)
        {
            HMAC mac;
            switch (algorithm)
            {
                case "HMAC-SHA-1": mac = new HMACSHA1(key); break;
                case "HMAC-SHA-256": mac = new HMACSHA256(key); break;
                case "HMAC-SHA-512": mac = new HMACSHA512(key); break;
                default: return "";
            }
            using (mac)
            {
                byte[] factor = BitConverter.GetBytes(counter);
                if (BitConverter.IsLittleEndian) Array.Reverse(factor);
                byte[] hash = mac.ComputeHash(factor);
                try
                {
                    int at = hash[hash.Length - 1] & 15;
                    int value = ((hash[at] & 127) << 24) | (hash[at + 1] << 16) |
                        (hash[at + 2] << 8) | hash[at + 3];
                    int modulus = 1;
                    for (int i = 0; i < digits; ++i) modulus *= 10;
                    return (value % modulus).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
                }
                finally { Clear(hash); }
            }
        }
    }
}
