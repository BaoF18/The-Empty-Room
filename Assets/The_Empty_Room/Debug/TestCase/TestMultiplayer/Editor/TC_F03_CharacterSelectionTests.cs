using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Auth;
using TER.Player.Character;
using TER.Player.Survival;
using UnityEngine;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-03 Character Selection, Catalog Wrapping, Ownership Filtering & Persistence.
    /// Calls real Unity classes: CharacterCatalog, CharacterDefinition, CharacterSelection, PlayerCharacterAppearance, AuthManager.
    /// </summary>
    [TestFixture]
    public class TC_F03_CharacterSelectionTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private CharacterCatalog catalog;
        private string previousSelectedId;
        private bool hadSelectedIdKey;

        [SetUp]
        public void SetUp()
        {
            hadSelectedIdKey = PlayerPrefs.HasKey(CharacterSelection.PlayerPrefsKey);
            previousSelectedId = PlayerPrefs.GetString(CharacterSelection.PlayerPrefsKey, string.Empty);

            catalog = ScriptableObject.CreateInstance<CharacterCatalog>();
            catalog.defaultCharacterId = "kane";
            catalog.characters = new List<CharacterDefinition>
            {
                CreateCharacter("kane", "Kane"),
                CreateCharacter("aria", "Aria"),
                CreateCharacter("viktor", "Viktor")
            };
            createdObjects.Add(catalog);
        }

        [TearDown]
        public void TearDown()
        {
            if (hadSelectedIdKey)
                PlayerPrefs.SetString(CharacterSelection.PlayerPrefsKey, previousSelectedId);
            else
                PlayerPrefs.DeleteKey(CharacterSelection.PlayerPrefsKey);
            PlayerPrefs.Save();

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private CharacterDefinition CreateCharacter(string id, string displayName)
        {
            var def = ScriptableObject.CreateInstance<CharacterDefinition>();
            def.characterId = id;
            def.displayName = displayName;
            createdObjects.Add(def);
            return def;
        }

        [Test]
        [Description("[TC-017] Normal: CharacterCatalog.GetOrDefault resolves valid character ID to matching CharacterDefinition")]
        public void TC017_CharacterCatalog_ResolvesValidCharacterId()
        {
            CharacterDefinition resolved = catalog.GetOrDefault("aria");

            Assert.IsNotNull(resolved, "Valid ID 'aria' must resolve to a CharacterDefinition.");
            Assert.AreEqual("aria", resolved.characterId);
            Assert.AreEqual("Aria", resolved.displayName);
        }

        [Test]
        [Description("[TC-018] Boundary: CharacterCatalog.Step wraps Next on last index to 0 and Prev on index 0 to last index (N-1)")]
        public void TC018_CharacterCatalog_WrapsNextAndPrevAtBoundaries()
        {
            // Last index ("viktor", index 2) + Next (+1) -> wraps cleanly to index 0 ("kane")
            CharacterDefinition wrappedNext = catalog.Step("viktor", +1);
            Assert.IsNotNull(wrappedNext);
            Assert.AreEqual("kane", wrappedNext.characterId, "Next on last index must wrap to index 0.");

            // First index ("kane", index 0) + Prev (-1) -> wraps cleanly to index N-1 ("viktor")
            CharacterDefinition wrappedPrev = catalog.Step("kane", -1);
            Assert.IsNotNull(wrappedPrev);
            Assert.AreEqual("viktor", wrappedPrev.characterId, "Prev on index 0 must wrap to index N-1.");
        }

        [Test]
        [Description("[TC-019] Abnormal: Unknown, empty, whitespace, or null character ID falls back safely to default 'kane'")]
        public void TC019_CharacterCatalog_UnknownOrEmptyIdFallsBackToKane()
        {
            Assert.AreEqual("kane", catalog.GetOrDefault("unknown_character_999").characterId);
            Assert.AreEqual("kane", catalog.GetOrDefault("").characterId);
            Assert.AreEqual("kane", catalog.GetOrDefault("   ").characterId);
            Assert.AreEqual("kane", catalog.GetOrDefault(null).characterId);
        }

        [Test]
        [Description("[TC-020] Rejected input: PlayerCharacterAppearance blocks character swap when catalog is missing or outside Lobby/Home")]
        public void TC020_CharacterAppearance_BlocksSwapOutsideLobbyOrWithoutCatalog()
        {
            var playerGo = new GameObject("TestPlayerAppearance_TC020");
            createdObjects.Add(playerGo);
            var appearance = playerGo.AddComponent<PlayerCharacterAppearance>();
            var survival = playerGo.AddComponent<PlayerSurvivalState>();

            // Missing catalog -> swap blocked
            Assert.IsFalse(appearance.CanChangeAppearance, "Swap must be rejected when catalog is unassigned.");

            var catalogField = typeof(PlayerCharacterAppearance).GetField("catalog", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(catalogField);
            catalogField.SetValue(appearance, catalog);

            string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isLobbyOrHome = activeScene == "Home" || activeScene == "Home 1"
                || activeScene == "Multiplayer" || activeScene == "Multiplayer 1";

            if (!isLobbyOrHome)
            {
                Assert.IsFalse(appearance.CanChangeAppearance, "Swap must be rejected outside Home/Lobby scenes.");
            }
            else
            {
                Assert.IsTrue(appearance.CanChangeAppearance, "Alive local player in Lobby/Home should be allowed to swap.");
                Assert.IsTrue(survival.IsAlive);
            }
        }

        [Test]
        [Description("[F-03] Persistence & Ownership Filter: CharacterSelection persists trimmed ID and StepFiltered skips unowned skins")]
        public void F03_CharacterSelection_PersistsChoiceAndSkipsUnownedSkins()
        {
            CharacterSelection.SelectedId = "  aria  ";
            Assert.AreEqual("aria", CharacterSelection.SelectedId, "SelectedId must trim whitespace and persist in PlayerPrefs.");

            CharacterSelection.SelectedId = "   ";
            Assert.AreEqual(CharacterSelection.DefaultId, CharacterSelection.SelectedId, "Blank selection must fall back to 'kane'.");

            var authGo = new GameObject("TestAuth_F03");
            createdObjects.Add(authGo);
            var auth = authGo.AddComponent<AuthManager>();

            var applyOwned = typeof(AuthManager).GetMethod("ApplyOwnedCharacters", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(applyOwned);
            applyOwned.Invoke(auth, new object[] { new[] { "kane", "viktor" } });

            // Stepping forward from 'kane' must skip unowned 'aria' and land on owned 'viktor'
            CharacterDefinition nextOwned = catalog.StepFiltered("kane", +1, id => auth.IsCharacterOwned(id));
            Assert.AreEqual("viktor", nextOwned.characterId, "StepFiltered must skip locked character 'aria'.");
            Assert.AreEqual(2, catalog.CountAllowed(id => auth.IsCharacterOwned(id)));
        }
    }
}

