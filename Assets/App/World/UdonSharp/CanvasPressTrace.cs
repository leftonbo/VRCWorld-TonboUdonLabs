using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.Udon.Common;

namespace App
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class CanvasPressTrace : UdonSharpBehaviour
    {
        private const int HistorySize = 16;
        private const string LogPrefix = "[CanvasPressTrace] ";

        [SerializeField] private TextMeshProUGUI traceDisplay;

        private string[] _history = new string[HistorySize];
        private int _sequence;
        private int _nextRow;
        private int _rowCount;
        private bool _displayDirty;

        public void _PointerDown()
        {
            Record("PointerDown", "-");
        }

        public void _PointerUp()
        {
            Record("PointerUp", "-");
        }

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            string hand = args.handType.ToString();
            Record(value ? "InputUse Down" : "InputUse Up", hand);
        }

        private void Record(string eventName, string hand)
        {
            int sequence = ++_sequence;
            int frame = Time.frameCount;
            double seconds = Time.realtimeSinceStartupAsDouble;
            string row = "#" + sequence + "    F" + frame + "    " + seconds.ToString("F3")
                + " s    " + eventName + "    " + hand;

            _history[_nextRow] = row;
            _nextRow = (_nextRow + 1) % HistorySize;
            _rowCount = Mathf.Min(_rowCount + 1, HistorySize);
            _displayDirty = true;
            Debug.Log(LogPrefix + row);
        }

        private void LateUpdate()
        {
            if (!_displayDirty)
                return;

            // Repaint once even if several callbacks were recorded in the same frame.
            _displayDirty = false;
            string rows = "";
            int firstRow = (_nextRow + HistorySize - _rowCount) % HistorySize;
            for (int i = 0; i < _rowCount; i++)
                rows += _history[(firstRow + i) % HistorySize] + "\n";

            traceDisplay.text = rows;
        }
    }
}
