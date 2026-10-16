using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Puzzles.Go
{
    public class GoBoardView : MonoBehaviour
    {
        [Header("Góc bàn — đặt empty đúng giao điểm")]
        [SerializeField] private Transform intersectionOrigin;
        [Tooltip("Giao điểm cuối hàng đầu, ô (18, 0).")]
        [SerializeField] private Transform intersectionRight;
        [Tooltip("Giao điểm cuối cột đầu, ô (0, 18).")]
        [SerializeField] private Transform intersectionForward;

        [Header("Prefab quân — tự gán")]
        [SerializeField] private GameObject blackStonePrefab;
        [SerializeField] private GameObject whiteStonePrefab;
        [SerializeField] private Transform stoneRoot;
        [Tooltip("Quân mờ theo chuột. Để trống nếu không dùng.")]
        [SerializeField] private Transform hoverStone;

        readonly Dictionary<int, GoStoneView> stones = new Dictionary<int, GoStoneView>();
        bool warnedMissingPrefab;

        public void Clear()
        {
            foreach (GoStoneView stone in stones.Values)
            {
                if (stone != null)
                    Destroy(stone.gameObject);
            }

            stones.Clear();
            ShowHover(-1);
        }

        public void ShowHover(int index)
        {
            if (hoverStone == null)
                return;

            bool show = index >= 0;
            hoverStone.gameObject.SetActive(show);
            if (!show)
                return;

            hoverStone.position = PositionOf(index);
        }

        public bool TryIndex(Vector3 worldPoint, out int index)
        {
            index = -1;
            if (!TryAxes(out Vector3 origin, out Vector3 right, out Vector3 forward))
                return false;

            Vector3 delta = worldPoint - origin;
            float rightLength = right.magnitude;
            float forwardLength = forward.magnitude;
            if (rightLength < 0.0001f || forwardLength < 0.0001f)
                return false;

            float spacingX = rightLength / (GoBoard.Size - 1);
            float spacingZ = forwardLength / (GoBoard.Size - 1);
            int x = Mathf.RoundToInt(Vector3.Dot(delta, right / rightLength) / spacingX);
            int y = Mathf.RoundToInt(Vector3.Dot(delta, forward / forwardLength) / spacingZ);
            if ((uint)x >= GoBoard.Size || (uint)y >= GoBoard.Size)
                return false;

            Vector3 nearest = PositionOf(GoBoard.Index(x, y));
            float limit = Mathf.Min(spacingX, spacingZ) * 0.48f;
            if ((worldPoint - nearest).sqrMagnitude > limit * limit)
                return false;

            index = GoBoard.Index(x, y);
            return true;
        }

        public Vector3 PositionOf(int index)
        {
            int x = index % GoBoard.Size;
            int y = index / GoBoard.Size;
            if (!TryAxes(out Vector3 origin, out Vector3 right, out Vector3 forward))
                return origin;

            float tx = x / (float)(GoBoard.Size - 1);
            float tz = y / (float)(GoBoard.Size - 1);
            return origin + right * tx + forward * tz;
        }

        public IEnumerator Present(GoPlayResult result, GoBoardAudio audio)
        {
            if (!result.Accepted || result.Passed)
                yield break;

            yield return PlaceStone(result.Move, result.Color);
            if (audio != null)
                audio.PlayPlace(PositionOf(result.Move));

            int[] taken = result.Captured;
            if (taken == null || taken.Length == 0)
                yield break;

            if (audio != null)
                audio.PlayCapture(PositionOf(taken[0]));

            for (int i = 0; i < taken.Length; i++)
            {
                int cell = taken[i];
                if (!stones.TryGetValue(cell, out GoStoneView stone) || stone == null)
                {
                    stones.Remove(cell);
                    continue;
                }

                yield return stone.PlayCapture();
                stones.Remove(cell);
                Destroy(stone.gameObject);
            }
        }

        IEnumerator PlaceStone(int index, int color)
        {
            GameObject prefab = color == GoBoard.Black ? blackStonePrefab : whiteStonePrefab;
            if (prefab == null)
            {
                if (!warnedMissingPrefab)
                {
                    warnedMissingPrefab = true;
                    Debug.LogWarning("GoBoardView chưa được gán prefab quân đen hoặc quân trắng.", this);
                }

                yield break;
            }

            Transform parent = stoneRoot != null ? stoneRoot : transform;
            GameObject stoneObject = Instantiate(prefab, parent);
            StripColliders(stoneObject);
            GoStoneView stone = stoneObject.GetComponent<GoStoneView>();
            if (stone == null)
                stone = stoneObject.AddComponent<GoStoneView>();

            stones[index] = stone;
            Vector3 rest = PositionOf(index);
            Vector3 up = intersectionOrigin != null ? intersectionOrigin.up : Vector3.up;
            yield return stone.PlayPlace(rest, up);
        }

        void OnDrawGizmos()
        {
            if (!TryAxes(out Vector3 origin, out Vector3 right, out Vector3 forward))
                return;

            Gizmos.color = new Color(0.9f, 0.75f, 0.3f);
            Gizmos.DrawLine(origin, origin + right);
            Gizmos.DrawLine(origin, origin + forward);
            Gizmos.DrawLine(origin + right, origin + right + forward);
            Gizmos.DrawLine(origin + forward, origin + right + forward);
        }

        bool TryAxes(out Vector3 origin, out Vector3 right, out Vector3 forward)
        {
            origin = default;
            right = default;
            forward = default;
            if (intersectionOrigin == null || intersectionRight == null || intersectionForward == null)
                return false;

            origin = intersectionOrigin.position;
            right = intersectionRight.position - origin;
            forward = intersectionForward.position - origin;
            return true;
        }

        static void StripColliders(GameObject stone)
        {
            Collider[] colliders = stone.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                Destroy(colliders[i]);
        }
    }
}
