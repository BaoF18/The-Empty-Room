using System;
using System.Collections;
using TER.Cheats;
using TER.Flags;
using TER.Interaction;
using TER.Player.Core;
using TER.Story;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TER.Puzzles.Go
{
    public class GoBoardInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private GoDifficulty difficulty = GoDifficulty.Medium;
        [SerializeField] private string unlockFlag = "go_won";
        [Tooltip("Gắn khi thua ván. Để trống nếu thua không bắn cờ.")]
        [SerializeField] private string failFlag = "go.failed";
        [SerializeField] private InteractionGate requirement;

        [Header("Kéo object có sẵn")]
        [SerializeField] private GoBoardView view;
        [SerializeField] private GoBoardInput input;
        [SerializeField] private GoSpectator spectator;
        [SerializeField] private GoStatusLabel status;
        [SerializeField] private GoBoardAudio boardAudio;
        [SerializeField] private GoGuidePanel guide;
        [SerializeField] private GoResultPanel winPanel;
        [SerializeField] private GoResultPanel losePanel;
        [Tooltip("Camera nhìn bàn. Để trống thì dùng camera đang bật.")]
        [SerializeField] private Camera tableCamera;

        [Header("Cheat")]
        [SerializeField] private string winCode = "win";
        [SerializeField] private string loseCode = "lose";

        readonly GoMatch match = new GoMatch();

        GameFlagStore flags;
        Camera playerCamera;
        string statusLine = "Bạn cầm quân đen và đi trước.";
        GameObject pendingPlayer;
        bool sessionOpen;
        bool guideOpen;
        bool resultOpen;
        bool resultWasWin;
        bool solved;
        bool waiting;
        int openedFrame = -1;
        IDisposable winCheat;
        IDisposable loseCheat;

        public string Prompt
        {
            get
            {
                if (solved)
                    return "Đã thắng";

                return "Nhấn E — Chơi cờ vây";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            return !solved && !sessionOpen && !guideOpen;
        }

        public void Interact(InteractionContext context)
        {
            if (!CanInteract(context))
                return;

            if (requirement.HasAnyCondition && !requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(
                    context,
                    requirement.ResolveFailMessage("Chưa đủ điều kiện."));
                return;
            }

            flags = context != null ? context.Flags : null;
            GameObject player = context != null ? context.Player : null;

            if (guide != null)
                ShowGuide(player);
            else
                OpenSession(player);
        }

        void Awake()
        {
            if (view == null)
                view = GetComponent<GoBoardView>();
            if (input == null)
                input = GetComponent<GoBoardInput>();
            if (spectator == null)
                spectator = GetComponent<GoSpectator>();
            if (status == null)
                status = GetComponent<GoStatusLabel>();
            if (boardAudio == null)
                boardAudio = GetComponent<GoBoardAudio>();
            if (guide == null)
                guide = GetComponent<GoGuidePanel>();

            if (guide != null)
            {
                guide.StartRequested += BeginFromGuide;
                guide.CloseRequested += CloseGuide;
            }

            if (winPanel != null)
                winPanel.PrimaryRequested += AcceptWin;
            if (losePanel != null)
            {
                losePanel.PrimaryRequested += Replay;
                losePanel.SecondaryRequested += LeaveAfterLoss;
            }

            GoBoardInput.SetActive(SessionCamera(), false);
        }

        void OnDestroy()
        {
            if (guide != null)
            {
                guide.StartRequested -= BeginFromGuide;
                guide.CloseRequested -= CloseGuide;
            }

            if (winPanel != null)
                winPanel.PrimaryRequested -= AcceptWin;
            if (losePanel != null)
            {
                losePanel.PrimaryRequested -= Replay;
                losePanel.SecondaryRequested -= LeaveAfterLoss;
            }
        }

        void OnDisable()
        {
            if (guideOpen)
                CloseGuide();
            if (sessionOpen)
                CloseSession();
        }

        void Update()
        {
            if (guideOpen && !sessionOpen)
            {
                Keyboard guideKeyboard = Keyboard.current;
                if (guideKeyboard != null &&
                    guideKeyboard.escapeKey.wasPressedThisFrame &&
                    Time.frameCount > openedFrame &&
                    !PlayerInteractionLock.EscapeHandledThisFrame)
                {
                    CloseGuide();
                }

                return;
            }

            if (!sessionOpen)
                return;

            if (resultOpen)
            {
                Keyboard resultKeyboard = Keyboard.current;
                if (resultKeyboard != null &&
                    resultKeyboard.escapeKey.wasPressedThisFrame &&
                    Time.frameCount > openedFrame &&
                    !PlayerInteractionLock.EscapeHandledThisFrame)
                {
                    if (resultWasWin)
                        AcceptWin();
                    else
                        LeaveAfterLoss();
                }

                return;
            }

            if (waiting)
                return;

            int hover = input != null ? input.HoverIndex() : -1;
            if (view != null && hover >= 0 && match.Board.Get(hover) != GoBoard.Empty)
                hover = -1;
            if (view != null)
                view.ShowHover(hover);

            if (Time.frameCount <= openedFrame)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null &&
                keyboard.escapeKey.wasPressedThisFrame &&
                !PlayerInteractionLock.EscapeHandledThisFrame)
            {
                CloseSession();
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            if (mouse.leftButton.wasPressedThisFrame && hover >= 0)
                StartCoroutine(PlayHuman(hover));
            else if (mouse.rightButton.wasPressedThisFrame)
                StartCoroutine(PlayHuman(GoBoard.Pass));
        }

        void ShowGuide(GameObject player)
        {
            pendingPlayer = player;
            guideOpen = true;
            openedFrame = Time.frameCount;
            PlayerInteractionLock.SetBusy(true);
            PlayerCameraController.LookLocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            guide.Show();
        }

        void BeginFromGuide()
        {
            if (!guideOpen)
                return;

            GameObject player = pendingPlayer;
            CloseGuide();
            OpenSession(player);
        }

        void CloseGuide()
        {
            if (!guideOpen)
                return;

            guideOpen = false;
            pendingPlayer = null;
            if (guide != null)
                guide.Hide();

            if (sessionOpen)
                return;

            PlayerCameraController.LookLocked = false;
            PlayerInteractionLock.SetBusy(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void OpenSession(GameObject player)
        {
            sessionOpen = true;
            waiting = false;
            openedFrame = Time.frameCount;
            statusLine = "Bạn cầm quân xanh và đi trước.";

            match.ResetBoard();
            if (view != null)
                view.Clear();

            spectator?.Listen(match);
            PlayerInteractionLock.SetBusy(true);
            PlayerCameraController.LookLocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            Camera aim = SessionCamera();
            if (aim != null)
            {
                playerCamera = FindPlayerCamera(player, aim);
                if (playerCamera != null)
                    GoBoardInput.SetActive(playerCamera, false);
                GoBoardInput.SetActive(aim, true);
            }

            BindCheats();
            RefreshStatus();
        }

        void BindCheats()
        {
            ReleaseCheats();
            winCheat = CheatCodes.Register(winCode, ForceWin);
            loseCheat = CheatCodes.Register(loseCode, ForceLose);
        }

        void ReleaseCheats()
        {
            if (winCheat != null)
                winCheat.Dispose();
            if (loseCheat != null)
                loseCheat.Dispose();

            winCheat = null;
            loseCheat = null;
        }

        void ForceWin()
        {
            ForceResult(true);
        }

        void ForceLose()
        {
            ForceResult(false);
        }

        void ForceResult(bool won)
        {
            if (!sessionOpen || solved)
                return;

            StopAllCoroutines();
            waiting = true;
            if (view != null)
                view.ShowHover(-1);

            StartCoroutine(Finish(won));
        }

        void CloseSession()
        {
            if (!sessionOpen)
                return;

            sessionOpen = false;
            waiting = false;
            HideResult();
            ReleaseCheats();
            StopAllCoroutines();
            spectator?.StopListening();

            if (view != null)
                view.ShowHover(-1);

            Camera aim = SessionCamera();
            if (aim != null)
                GoBoardInput.SetActive(aim, false);
            if (playerCamera != null)
                GoBoardInput.SetActive(playerCamera, true);

            PlayerCameraController.LookLocked = false;
            PlayerInteractionLock.SetBusy(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            status?.Hide();
        }

        IEnumerator PlayHuman(int move)
        {
            waiting = true;
            if (view != null)
                view.ShowHover(-1);

            GoPlayResult result = match.Commit(move, GoBoard.Black);
            if (result.Accepted && result.Passed)
            {
                Debug.Log(
                    $"[Go] Người chơi (xanh) bỏ lượt. ConsecutivePasses={match.Board.ConsecutivePasses}, " +
                    $"Xanh={match.Board.BlackScore:0.0}, Trắng={match.Board.WhiteScore:0.0}");
            }

            if (!result.Accepted)
                boardAudio?.PlayRejected();

            if (view != null)
                yield return view.Present(result, boardAudio);

            if (!sessionOpen)
                yield break;

            if (!result.Accepted)
            {
                statusLine = "Nước không hợp lệ.";
                RefreshStatus();
                waiting = false;
                yield break;
            }

            if (match.Board.IsOver)
            {
                yield return Finish(match.PlayerWon());
                yield break;
            }

            spectator?.OnThinking();
            statusLine = "Trắng đang nghĩ...";
            RefreshStatus();
            yield return null;
            if (!sessionOpen)
                yield break;

            int reply = match.ChooseWhite(difficulty);
            GoPlayResult aiResult = match.Commit(reply, GoBoard.White);
            if (!aiResult.Accepted)
                aiResult = match.Commit(GoBoard.Pass, GoBoard.White);

            if (aiResult.Accepted && aiResult.Passed)
            {
                Debug.Log(
                    $"[Go] AI (Trắng) bỏ lượt. ConsecutivePasses={match.Board.ConsecutivePasses}, " +
                    $"Đen={match.Board.BlackScore:0.0}, Trắng={match.Board.WhiteScore:0.0}");
            }

            if (view != null)
                yield return view.Present(aiResult, boardAudio);

            if (!sessionOpen)
                yield break;

            if (match.Board.IsOver)
            {
                yield return Finish(match.PlayerWon());
                yield break;
            }

            statusLine = "Đến lượt bạn.";
            RefreshStatus();
            waiting = false;
        }

        IEnumerator Finish(bool won)
        {
            Debug.Log(
                $"[Go] Ván kết thúc: {(won ? "Xanh (Người chơi) THẮNG" : "Trắng (AI) THẮNG")} | " +
                $"Đen={match.Board.BlackScore:0.0}, Trắng={match.Board.WhiteScore:0.0}");
            spectator?.OnEnded(won);
            boardAudio?.PlayResult(won);
            statusLine = won ? "Bạn thắng." : "Bạn thua.";
            RefreshStatus();

            if (!won)
                RaiseFlag(failFlag);

            GoResultPanel panel = won ? winPanel : losePanel;
            if (panel != null)
            {
                ShowResult(won);
                yield break;
            }

            yield return new WaitForSeconds(1.2f);
            if (!sessionOpen)
                yield break;

            if (won)
            {
                solved = true;
                RaiseFlag(unlockFlag);

                CloseSession();
                yield break;
            }

            BeginRematch();
        }

        void ShowResult(bool won)
        {
            HideResult();
            resultOpen = true;
            resultWasWin = won;
            waiting = true;
            openedFrame = Time.frameCount;
            if (view != null)
                view.ShowHover(-1);

            GoResultPanel panel = won ? winPanel : losePanel;
            panel.Show();
        }

        void HideResult()
        {
            resultOpen = false;
            if (winPanel != null)
                winPanel.Hide();
            if (losePanel != null)
                losePanel.Hide();
        }

        void AcceptWin()
        {
            if (!resultOpen || !resultWasWin)
                return;

            HideResult();
            solved = true;
            RaiseFlag(unlockFlag);

            CloseSession();
        }

        void Replay()
        {
            if (!resultOpen || resultWasWin)
                return;

            HideResult();
            BeginRematch();
        }

        void LeaveAfterLoss()
        {
            if (!resultOpen || resultWasWin)
                return;

            HideResult();
            CloseSession();
        }

        void BeginRematch()
        {
            match.ResetBoard();
            if (view != null)
                view.Clear();

            statusLine = "Ván mới. Bạn đi trước.";
            RefreshStatus();
            waiting = false;
        }

        void RaiseFlag(string flag)
        {
            if (string.IsNullOrEmpty(flag))
                return;

            if (flags == null)
                flags = GameFlagStore.FindActiveStore();

            if (flags != null)
                flags.Set(flag);
        }

        void RefreshStatus()
        {
            if (status == null)
                return;

            string level = difficulty == GoDifficulty.Easy
                ? "Dễ"
                : difficulty == GoDifficulty.Hard ? "Khó" : "Vừa";

            status.Show(
                $"Cờ vây — {level}\n" +
                $"Đen {match.Board.BlackScore:0.0}  —  Trắng {match.Board.WhiteScore:0.0}\n" +
                statusLine);
        }

        Camera SessionCamera()
        {
            if (input != null && input.AimCamera != null)
                return input.AimCamera;

            return tableCamera;
        }

        static Camera FindPlayerCamera(GameObject player, Camera aim)
        {
            if (player != null)
            {
                Camera[] cameras = player.GetComponentsInChildren<Camera>(true);
                for (int i = 0; i < cameras.Length; i++)
                {
                    if (cameras[i] != null && cameras[i] != aim)
                        return cameras[i];
                }
            }

            if (Camera.main != null && Camera.main != aim)
                return Camera.main;

            return null;
        }
    }
}
