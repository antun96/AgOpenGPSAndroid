using System;
using System.Security.Cryptography;
using System.Text;

namespace AgOpenGPS.Mobile.Core
{
    /// <summary>
    /// Features that stay hidden until unlocked with a code in Settings (AutoSteer). Only the code's
    /// hash is kept here. The source is public, so this is not security: it is a deliberate step, so
    /// that nobody switches on a self-steering tractor by accident.
    /// </summary>
    public static class FeatureLock
    {
        private const string AutoSteerHash = "bfeecbbbccc3047dc713d2eb67ce391b6604c03b5c70c19cf3a65ea75b1c8b2c";

        /// <summary>True when the code unlocks AutoSteer (spaces ignored).</summary>
        public static bool UnlocksAutoSteer(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return false;
            return Hash(code.Replace(" ", "").Trim()) == AutoSteerHash;
        }

        internal static string Hash(string code)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes("centriranje:" + code));
                var sb = new StringBuilder(64);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
