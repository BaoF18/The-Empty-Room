using System.Text.RegularExpressions;
using NUnit.Framework;
using TER.Services;
using TER.Voice;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Unit tests verifying deterministic Vivox channel/profile sanitization and SessionManager voice channel naming.
    /// Ensures Vietnamese accents, spaces, special characters, and >200-char inputs never cause Vivox ChannelId errors.
    /// </summary>
    [TestFixture]
    public class TC_VivoxChannelSanitizationTests
    {
        private static readonly Regex SafeVivoxPattern = new Regex("^[a-zA-Z0-9_-]+$", RegexOptions.Compiled);

        [Test]
        public void SanitizeChannelName_VietnameseSpacesAndSpecialChars_ReturnsValidAsciiWithin64Chars()
        {
            const string raw = "Phòng của Quyền @#$ 123!";
            string sanitized = VivoxManager.SanitizeChannelName(raw);

            Assert.IsFalse(string.IsNullOrEmpty(sanitized), "Sanitized channel name must not be empty.");
            Assert.LessOrEqual(sanitized.Length, VivoxManager.MaxChannelNameLength, "Channel length must be <= 64.");
            Assert.IsTrue(SafeVivoxPattern.IsMatch(sanitized), $"Channel '{sanitized}' must match ^[a-zA-Z0-9_-]+$.");
        }

        [Test]
        public void SanitizeChannelName_IsDeterministicAndDistinguishesDifferentRooms()
        {
            const string sameInput = "Phòng của Quyền @#$ 123!";
            string first = VivoxManager.SanitizeChannelName(sameInput);
            string second = VivoxManager.SanitizeChannelName(sameInput);

            Assert.AreEqual(first, second, "Same raw input must always produce the exact same Vivox channel.");

            string room1 = VivoxManager.SanitizeChannelName("Phòng 1");
            string room2 = VivoxManager.SanitizeChannelName("Phòng 2");
            Assert.AreNotEqual(room1, room2, "Different room names ('Phòng 1' vs 'Phòng 2') must produce distinct channels.");

            string accentA = VivoxManager.SanitizeChannelName("Phòng");
            string accentB = VivoxManager.SanitizeChannelName("Phống");
            Assert.AreNotEqual(accentA, accentB, "Names differing only by Vietnamese diacritics must not collide.");
        }

        [Test]
        public void SanitizeChannelName_Over250CharsOrEmpty_ProducesValidChannelWithoutException()
        {
            string veryLong = "Phòng_" + new string('A', 260) + "_TiếngViệt!@#";
            string sanitizedLong = VivoxManager.SanitizeChannelName(veryLong);

            Assert.IsFalse(string.IsNullOrEmpty(sanitizedLong));
            Assert.LessOrEqual(sanitizedLong.Length, VivoxManager.MaxChannelNameLength);
            Assert.IsTrue(SafeVivoxPattern.IsMatch(sanitizedLong));

            string sanitizedEmpty = VivoxManager.SanitizeChannelName(string.Empty);
            string sanitizedNull = VivoxManager.SanitizeChannelName(null);
            string sanitizedSpaces = VivoxManager.SanitizeChannelName("     ");

            Assert.IsFalse(string.IsNullOrEmpty(sanitizedEmpty));
            Assert.LessOrEqual(sanitizedEmpty.Length, VivoxManager.MaxChannelNameLength);
            Assert.IsTrue(SafeVivoxPattern.IsMatch(sanitizedEmpty));

            Assert.AreEqual(sanitizedEmpty, sanitizedNull, "Null and empty inputs should deterministically map to the same fallback.");
            Assert.IsTrue(SafeVivoxPattern.IsMatch(sanitizedSpaces));
            Assert.LessOrEqual(sanitizedSpaces.Length, VivoxManager.MaxChannelNameLength);
        }

        [Test]
        public void BuildVoiceChannelName_PrefersImmutableSessionIdAndMatchesAcrossHostAndClients()
        {
            const string sharedSessionId = "8f4b2c10-91a3-4d2e-b7c1-0a98e6f54321";
            const string sharedCode = "XK92QP";

            string hostChannel = SessionManager.BuildVoiceChannelName(sharedSessionId, sharedCode, "Phòng của Quyền!");
            string clientByCodeChannel = SessionManager.BuildVoiceChannelName(sharedSessionId, sharedCode, "Phòng của Quyền!");
            string clientByIdChannel = SessionManager.BuildVoiceChannelName(sharedSessionId, sharedCode, "Different Display Name");

            Assert.AreEqual(hostChannel, clientByCodeChannel);
            Assert.AreEqual(hostChannel, clientByIdChannel, "Host and all Clients in the same session must share one voice channel.");
            Assert.IsTrue(hostChannel.StartsWith("ter_room_"), "Channel should carry the ter_room_ prefix.");
            Assert.LessOrEqual(hostChannel.Length, VivoxManager.MaxChannelNameLength);
            Assert.IsTrue(SafeVivoxPattern.IsMatch(hostChannel));

            // Fallback to Session.Code when Session.Id is absent.
            string fallbackCodeChannel = SessionManager.BuildVoiceChannelName(null, sharedCode, "Phòng bí mật");
            Assert.AreEqual("ter_room_XK92QP", fallbackCodeChannel);
        }

        [Test]
        public void SanitizeProfileAndDisplayName_HandleVietnameseAndLongNamesSafely()
        {
            string profile = VivoxManager.SanitizeProfileName("Nguyễn Hữu Quyền Siêu Dài 1234567890 @#$");
            Assert.IsFalse(string.IsNullOrEmpty(profile));
            Assert.LessOrEqual(profile.Length, 30, "UGS Profile name must be <= 30 chars.");
            Assert.IsTrue(SafeVivoxPattern.IsMatch(profile), "UGS Profile name must match ^[a-zA-Z0-9_-]+$.");

            string displayName = VivoxManager.SanitizeDisplayName("  " + new string('X', 100) + "  ");
            Assert.IsFalse(string.IsNullOrEmpty(displayName));
            Assert.LessOrEqual(displayName.Length, 63, "Vivox DisplayName must be <= 63 chars.");
            Assert.AreEqual("Player", VivoxManager.SanitizeDisplayName("   "));
        }
    }
}

