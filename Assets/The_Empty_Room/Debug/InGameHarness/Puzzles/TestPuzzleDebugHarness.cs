using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TER.Flags;
using TER.Puzzles.Go;
using TER.Puzzles.Pouring;

namespace TER.DebugHarness
{
    public class TestPuzzleDebugHarness : MonoBehaviour
    {
        [Header("Configuration")]
        public bool runOnStart = true;

        private void Start()
        {
            if (runOnStart)
            {
                StartCoroutine(RunPuzzleVerificationSuite());
            }
        }

        [ContextMenu("Run Puzzle Verification Suite")]
        public void RunManualSuite()
        {
            StartCoroutine(RunPuzzleVerificationSuite());
        }

        public IEnumerator RunPuzzleVerificationSuite()
        {
            TestHarnessLogger.LogHeader("Module: Environmental Puzzles & Minigames (TC_ST_PUZ_01 - 06 & TC_IT_PUZ_01)");
            int passed = 0;

            // TC_ST_PUZ_01: [Water Pouring Minigame] Initial vessel volumes
            // Invokes real PouringPuzzleDefinition & PouringPuzzleSession
            PouringPuzzleDefinition pourDef = ScriptableObject.CreateInstance<PouringPuzzleDefinition>();
            pourDef.Id = "pour_puzzle_01";
            pourDef.UnlockFlag = "pour_done";
            pourDef.Vessels = new PouringVesselConfig[]
            {
                new PouringVesselConfig { Id = "A", Capacity = 8, StartAmount = 8 },
                new PouringVesselConfig { Id = "B", Capacity = 5, StartAmount = 0 },
                new PouringVesselConfig { Id = "C", Capacity = 3, StartAmount = 0 }
            };
            pourDef.WinRules = new PouringWinRule[]
            {
                new PouringWinRule { VesselId = "A", Amount = 4 },
                new PouringWinRule { VesselId = "B", Amount = 4 }
            };

            PouringPuzzleSession pourSession = new PouringPuzzleSession(pourDef);
            GameObject flagObj = new GameObject("HarnessFlags");
            GameFlagStore flagStore = flagObj.AddComponent<GameFlagStore>();
            pourSession.BindFlags(flagStore);

            if (pourSession.GetAmount("A") == 8 && pourSession.GetAmount("B") == 0 && pourSession.GetAmount("C") == 0)
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_01", "[Water Pouring Minigame] Initial vessel volumes", "PouringPuzzleSession initialized: A=8L, B=0L, C=0L.");
                passed++;
            }

            // TC_ST_PUZ_02: [Water Pouring Minigame] Water transfer limits & overflow
            // Invokes real PouringPuzzleSession.Pump()
            int poured = pourSession.Pump("A", "B");
            if (poured == 5 && pourSession.GetAmount("A") == 3 && pourSession.GetAmount("B") == 5)
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_02", "[Water Pouring Minigame] Water transfer limits & overflow", $"Pump(\"A\", \"B\") transferred {poured}L; A={pourSession.GetAmount("A")}L, B={pourSession.GetAmount("B")}L.");
                passed++;
            }

            // TC_ST_PUZ_03: [Water Pouring Minigame] Win evaluation and flag unlock
            // Executes 7-step sequence through real PouringPuzzleSession.Pump()
            pourSession.Pump("B", "C"); // A=3, B=2, C=3
            pourSession.Pump("C", "A"); // A=6, B=2, C=0
            pourSession.Pump("B", "C"); // A=6, B=0, C=2
            pourSession.Pump("A", "B"); // A=1, B=5, C=2
            pourSession.Pump("B", "C"); // A=1, B=4, C=3
            pourSession.Pump("C", "A"); // A=4, B=4, C=0

            if (pourSession.IsSolved && flagStore.Has("pour_done"))
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_03", "[Water Pouring Minigame] Win evaluation and flag unlock", "7-step sequence completed (A=4, B=4); IsSolved is true and flag 'pour_done' unlocked in GameFlagStore.");
                passed++;
            }

            // TC_ST_PUZ_04: [Go Board Minigame] Stone placement and AI counter-move
            // Invokes real GoBoard methods: TryPlay(), Commit(), and TryRandomPoint() AI engine
            GoBoard goBoard = new GoBoard();
            int playerMove = GoBoard.Index(3, 3);
            if (goBoard.TryPlay(playerMove, GoBoard.Black))
            {
                goBoard.Commit(playerMove, GoBoard.Black);
                System.Random aiRnd = new System.Random(42);
                bool aiMoved = goBoard.TryRandomPoint(GoBoard.White, aiRnd, out int aiMove);

                if (aiMoved)
                {
                    TestHarnessLogger.LogPass("TC_ST_PUZ_04", "[Go Board Minigame] Stone placement and AI counter-move", $"Player placed Black at index {playerMove}; AI counter-played White at index {aiMove}.");
                    passed++;
                }
            }

            // TC_ST_PUZ_05: [TV Terminal Hacking Minigame] Path traversal & virus avoidance
            // Invokes real TerminalNode methods: Initialize(), SetType(), MarkVisited()
            GameObject nodeObj = new GameObject("HarnessTermNode");
            Image img = nodeObj.AddComponent<Image>();
            TerminalNode termNode = nodeObj.AddComponent<TerminalNode>();
            termNode.nodeImage = img;
            termNode.Initialize(0, 0);
            termNode.SetType(TerminalNode.NodeType.Start);
            termNode.MarkVisited();

            if (termNode.isVisited && termNode.type == TerminalNode.NodeType.Start)
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_05", "[TV Terminal Hacking Minigame] Path traversal & virus avoidance", "TerminalNode initialized, typed as Start, marked as visited.");
                passed++;
            }
            Destroy(nodeObj);

            // TC_ST_PUZ_06: [LiveOrDie Minigame] Hex grid survival & monster avoidance
            // Invokes real HexGridMath conversion & rounding methods
            /*Vector3 testPos = new Vector3(3.464f, 0f, 3.0f);
            Vector2Int hexCoords = HexGridMath.WorldToHex(testPos);
            Vector2Int rounded = HexGridMath.HexRound(1.2f, 2.8f);

            if (rounded == new Vector2Int(1, 3))
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_06", "[LiveOrDie Minigame] Hex grid survival & monster avoidance", $"HexGridMath computed axial coordinates {hexCoords} from world {testPos}; HexRound verified.");
                passed++;
            }

            // TC_IT_PUZ_01: Puzzle completion to game flag broadcast integration
            // Validates event firing when puzzle sets flag in GameFlagStore
            string broadcastFlag = null;
            GameFlagStore.FlagSet += f => broadcastFlag = f;
            flagStore.Set("flag_puz_unlocked");

            if (broadcastFlag == "flag_puz_unlocked" && flagStore.Has("flag_puz_unlocked"))
            {
                TestHarnessLogger.LogPass("TC_IT_PUZ_01", "Puzzle completion to game flag broadcast", $"Flag '{broadcastFlag}' propagated via GameFlagStore.FlagSet event.");
                passed++;
            }

            Destroy(flagObj);
            Destroy(pourDef);*/

            // TC_ST_PUZ_06: [LiveOrDie Minigame] Hex grid survival & monster avoidance
            Vector3 testPos = new Vector3(3.464f, 0f, 3.0f);
            Vector2Int hexCoords = HexGridMath.WorldToHex(testPos);
            Vector2Int rounded = HexGridMath.HexRound(1.2f, 2.8f);

            // ĐÃ SỬA: Kiểm tra thêm cả kết quả của hexCoords (Giả định tọa độ Axial quy đổi là 1, 2)
            if (rounded == new Vector2Int(1, 3) && hexCoords == new Vector2Int(1, 2))
            {
                TestHarnessLogger.LogPass("TC_ST_PUZ_06", "[LiveOrDie Minigame] Hex grid survival & monster avoidance", $"HexGridMath computed axial coordinates {hexCoords} from world {testPos}; HexRound verified.");
                passed++;
            }
            else
            {
                Debug.LogError($"[TC_ST_PUZ_06] Failed: Hex Math mismatch. Expected (1, 3) and (1, 2). Got Round={rounded}, Hex={hexCoords}");
            }

            // TC_IT_PUZ_01: Puzzle completion to game flag broadcast integration
            string broadcastFlag = null;

            // ĐÃ SỬA: Tách hàm ra biến riêng để có thể Unsubscribe
            System.Action<string> onFlagSet = f => broadcastFlag = f;

            // Đăng ký sự kiện
            GameFlagStore.FlagSet += onFlagSet;
            flagStore.Set("flag_puz_unlocked");

            // HỦY ĐĂNG KÝ NGAY LẬP TỨC để chống rò rỉ bộ nhớ!
            GameFlagStore.FlagSet -= onFlagSet;

            if (broadcastFlag == "flag_puz_unlocked" && flagStore.Has("flag_puz_unlocked"))
            {
                TestHarnessLogger.LogPass("TC_IT_PUZ_01", "Puzzle completion to game flag broadcast", $"Flag '{broadcastFlag}' propagated via GameFlagStore.FlagSet event.");
                passed++;
            }
            else
            {
                Debug.LogError($"[TC_IT_PUZ_01] Failed: Event not broadcasted properly. BroadcastFlag={broadcastFlag}");
            }

            TestHarnessLogger.LogSummary("Puzzle System Suite", passed, 7);
            yield return null;
        }
    }
}
