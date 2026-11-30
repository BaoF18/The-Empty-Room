using System;
using UnityEngine;

namespace TER.TDKHOA.PangeaTrade
{
    [Serializable]
    public struct QuizOptionEntry
    {
        public string text;
        public bool isCorrect;
    }

    /// <summary>
    /// ScriptableObject representing a single offline quiz question with 4 fixed options
    /// and support for one or multiple correct answers.
    /// </summary>
    [CreateAssetMenu(fileName = "QuizQuestion_", menuName = "TER/Pangea/Quiz Question")]
    public class PangeaQuizQuestionSO : ScriptableObject
    {
        public const int OptionCount = 4;

        [TextArea(2, 5)]
        [SerializeField] private string question;

        [SerializeField] private QuizOptionEntry[] options = new QuizOptionEntry[OptionCount];

        public string Question => question;

        private void OnValidate()
        {
            if (options == null || options.Length != OptionCount)
            {
                var resized = new QuizOptionEntry[OptionCount];
                if (options != null)
                {
                    int copyCount = Mathf.Min(options.Length, OptionCount);
                    for (int i = 0; i < copyCount; i++)
                    {
                        resized[i] = options[i];
                    }
                }
                options = resized;
            }
        }

        public bool IsValid()
        {
            if (string.IsNullOrWhiteSpace(question) || options == null || options.Length != OptionCount)
                return false;

            bool hasCorrectOption = false;
            for (int i = 0; i < OptionCount; i++)
            {
                if (string.IsNullOrWhiteSpace(options[i].text))
                    return false;

                if (options[i].isCorrect)
                    hasCorrectOption = true;
            }

            return hasCorrectOption;
        }

        public TradeQuizItem ToTradeQuizItem()
        {
            string[] optionTexts = new string[OptionCount];
            bool[] correctMask = new bool[OptionCount];
            int firstCorrectIndex = -1;

            for (int i = 0; i < OptionCount; i++)
            {
                optionTexts[i] = options[i].text.Trim();
                correctMask[i] = options[i].isCorrect;
                if (options[i].isCorrect && firstCorrectIndex < 0)
                    firstCorrectIndex = i;
            }

            return new TradeQuizItem(question.Trim(), optionTexts, firstCorrectIndex, correctMask);
        }
    }
}
