using UnityEngine;

namespace TER.Puzzles
{
    [CreateAssetMenu(fileName = "PuzzleDefinition", menuName = "TER/Puzzles/Puzzle Definition")]
    public class PuzzleDefinition : ScriptableObject
    {
        public string Id;
        public string DisplayName;
        public string Prompt = "Nhấn E — Giải đố";
        public string Combination = "123";
        public string UnlockFlag;
        public string LockedMessage = "Nhìn bảng ghi chú để tìm mật mã.";
    }
}
