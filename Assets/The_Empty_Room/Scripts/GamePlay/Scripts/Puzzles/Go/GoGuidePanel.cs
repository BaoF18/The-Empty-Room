using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TER.Puzzles.Go
{
    public class GoGuidePanel : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Button startButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text body;
        [SerializeField] private bool writeDefaultText = true;

        public event Action StartRequested;
        public event Action CloseRequested;

        bool showing;

        void Awake()
        {
            if (writeDefaultText && body != null)
                body.text = DefaultText;

            if (startButton != null)
                startButton.onClick.AddListener(RaiseStart);
            if (closeButton != null)
                closeButton.onClick.AddListener(RaiseClose);

            if (!showing)
                Hide();
        }

        void OnDestroy()
        {
            if (startButton != null)
                startButton.onClick.RemoveListener(RaiseStart);
            if (closeButton != null)
                closeButton.onClick.RemoveListener(RaiseClose);
        }

        public void Show()
        {
            showing = true;
            if (root != null)
                root.SetActive(true);
        }

        public void Hide()
        {
            showing = false;
            if (root != null)
                root.SetActive(false);
        }

        void RaiseStart()
        {
            StartRequested?.Invoke();
        }

        void RaiseClose()
        {
            CloseRequested?.Invoke();
        }

        const string DefaultText =
            "Bạn cầm quân đen và đi trước.\n" +
            "Chuột trái: đặt quân lên giao điểm trống.\n" +
            "Chuột phải: bỏ lượt.\n" +
            "Esc: thoát.\n\n" +
            "Quân cần ít nhất một ô trống kề cạnh. Nhóm đối phương hết chỗ thở sẽ bị ăn. Không được đặt nước tự sát, cũng không được đặt lại ngay thế cờ vừa bị phá.\n\n" +
            "Hai lần bỏ lượt liên tiếp thì tính điểm. Trắng được cộng 5.5 điểm. Đen thắng khi điểm đen cao hơn.";
    }
}
