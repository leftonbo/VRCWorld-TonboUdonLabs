using System.Text;
using UdonSharp;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace App
{
    [DefaultExecutionOrder(-1000)]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchBenchmark : UdonSharpBehaviour
    {
        private const int Cases = 37;
        private const int Rounds = 5;
        private const int InitiallyIdle = 240;
        private const int Settle = 16;
        private const int Warmup = 24;
        private const int Samples = 96;
        private const int SparsePlacement = 128;
        private const int ChurnActive = 8;

        public GameObject[] Slots;
        public UpdateDispatchItem[] Direct;
        public UpdateDispatchGatedItem[] Gated;
        public UpdateDispatchTickItem[] TickItems;
        public UpdateDispatchManager Manager;
        public UpdateDispatchRotation Rotation;

        private int[] _placements = { 1, 32, 128, 512 };
        private int[] _activeCounts = { 0, 1, 8, 32, 64, 128 };
        private int[] _strides = { 17, 23, 31, 13, 29 };
        private long[] _elapsed = new long[Samples];
        private long[] _dispatchElapsed = new long[Samples];
        private long[] _startTicks = new long[Samples];
        private int[] _frameNumbers = new int[Samples];
        private StringBuilder _output = new StringBuilder(4080);
        private int _phaseFrame = -InitiallyIdle;
        private int _run;
        private int _order;
        private int _case;
        private int _mode;
        private int _placed;
        private int _active;
        private int _sample = -1;
        private int _head;
        private int _failures;
        private bool _churn;
        private bool _running;
        private long _start;
        private long _dispatchEnd;

        private void Start()
        {
            if (Slots.Length != 512 || Direct.Length != 512 || Gated.Length != 512 ||
                TickItems.Length != 512 || Manager == null || Rotation == null)
            {
                Debug.LogError("[T486:ERROR] Invalid scene configuration");
                enabled = false;
                return;
            }

            Debug.Log("[T486:BEGIN] frequency=" + Stopwatch.Frequency + " highResolution=" + Stopwatch.IsHighResolution
                      + " windows=2");
        }

        private void Update()
        {
            if (!_running) return;
            _sample = _phaseFrame - Settle - Warmup;
            if (_sample >= 0) _start = Stopwatch.GetTimestamp();
        }

        private void LateUpdate()
        {
            // The SDK drains pending Update registrations after the final Udon Update.
            // Read the clock in LateUpdate so those changes are inside the window.
            long end = Stopwatch.GetTimestamp();
            if (_sample >= 0)
            {
                _startTicks[_sample] = _start;
                _elapsed[_sample] = end - _start;
                _dispatchElapsed[_sample] = _dispatchEnd - _start;
                _frameNumbers[_sample] = Time.frameCount;
                _sample = -1;
            }

            _phaseFrame++;
            if (!_running)
            {
                if (_phaseFrame == 0) Configure();
                return;
            }

            if (_phaseFrame == Settle) ResetCounters();
            if (_phaseFrame != Settle + Warmup + Samples) return;

            ExportBlock();
            _order++;
            if (_order == Cases)
            {
                _order = 0;
                _run++;
            }

            if (_run < Rounds)
            {
                Configure();
                return;
            }

            Rotation.enabled = false;
            Manager.enabled = false;
            for (int i = 0; i < Slots.Length; i++) Slots[i].SetActive(false);
            Debug.Log("[T486:END] blocks=" + (Cases * Rounds) + " rows=" + (Cases * Rounds * Samples)
                      + " failures=" + _failures);
            enabled = false;
        }

        private void Configure()
        {
            _case = (7 + _run * 11 + _order * _strides[_run]) % Cases;
            _churn = _case >= 34;
            if (_case < 16)
            {
                _placed = _placements[_case / 4];
                _mode = _case % 4;  // 0 baseline, 1 direct, 2 manager Tick, 3 inline.
                _active = _mode == 0 ? 0 : _placed;
            }
            else
            {
                _placed = SparsePlacement;
                int variant = _churn ? _case - 34 : _case - 16;
                _active = _churn ? ChurnActive : _activeCounts[variant / 3];
                int method = variant % 3;
                _mode = method == 0 ? 4 : method == 1 ? 1 : 2;  // 4 gated.
            }

            Rotation.enabled = true;
            Manager.ActiveCount = 0;
            Manager.UseInlineCounters = _mode == 3;
            Manager.enabled = _mode == 2 || _mode == 3;
            for (int i = 0; i < Slots.Length; i++)
            {
                bool active = i < _active;
                Direct[i].enabled = _mode == 1 && active;
                Gated[i].enabled = _mode == 4 && i < _placed;
                Gated[i].Running = _mode == 4 && active;
                Slots[i].SetActive(i < _placed);
                if (_mode == 2 && active) Manager.Register(i, TickItems[i]);
            }

            if (_mode == 3) Manager.ActiveCount = _active;
            _phaseFrame = 0;
            _running = true;
            _head = 0;
        }

        private void ResetCounters()
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                Direct[i].Count = 0;
                Gated[i].Count = 0;
                TickItems[i].Count = 0;
                Manager.InlineCounts[i] = 0;
            }

        }

        public void FinishUpdate()
        {
            if (_churn && _phaseFrame >= Settle) Rotate();
            if (_sample >= 0) _dispatchEnd = Stopwatch.GetTimestamp();
        }

        private void Rotate()
        {
            // Change the set after its Update so all three modes apply it on the next frame.
            int outgoing = _head;
            int incoming = (_head + ChurnActive) % SparsePlacement;
            if (_mode == 4)
            {
                Gated[outgoing].Running = false;
                Gated[incoming].Running = true;
            }
            else if (_mode == 1)
            {
                Direct[outgoing].enabled = false;
                Direct[incoming].enabled = true;
            }
            else
            {
                Manager.Unregister(outgoing);
                Manager.Register(incoming, TickItems[incoming]);
            }

            _head = (_head + 1) % SparsePlacement;
        }

        private void ExportBlock()
        {
            int wrong = 0;
            int total = 0;
            int frames = Warmup + Samples;
            for (int i = 0; i < Slots.Length; i++)
            {
                int expected = i < _active ? frames : 0;
                if (_churn && i < SparsePlacement)
                {
                    expected = 0;
                    for (int offset = 0; offset < ChurnActive; offset++)
                    {
                        int head = (i - offset + SparsePlacement) % SparsePlacement;
                        if (head < frames) expected++;
                    }
                }

                int direct = Direct[i].Count;
                int gated = Gated[i].Count;
                int tick = TickItems[i].Count;
                int inline = Manager.InlineCounts[i];
                total += direct + gated + tick + inline;
                if (direct != (_mode == 1 ? expected : 0)
                    || gated != (_mode == 4 ? expected : 0)
                    || tick != (_mode == 2 ? expected : 0)
                    || inline != (_mode == 3 ? expected : 0))
                {
                    if (wrong == 0)
                        Debug.LogError("[T486:ERROR] case=" + _case + " index=" + i + " expected=" + expected
                                       + " direct=" + direct + " gated=" + gated + " tick=" + tick + " inline=" + inline);
                    wrong++;
                }
            }

            _failures += wrong;
            _output.Clear();
            _output.Append("[T486:BLOCK] ");
            _output.Append(_run); _output.Append(',');
            _output.Append(_order); _output.Append(',');
            _output.Append(_case); _output.Append(',');
            _output.Append(wrong); _output.Append(',');
            _output.Append(total); _output.Append(',');
            _output.Append(_placed); _output.Append(',');
            _output.Append(_active);
            for (int i = 0; i < Samples; i++)
            {
                _output.Append(';');
                _output.Append(_frameNumbers[i]); _output.Append(',');
                _output.Append(_startTicks[i]); _output.Append(',');
                _output.Append(_elapsed[i]); _output.Append(',');
                _output.Append(_dispatchElapsed[i]);
            }
            Debug.Log(_output.ToString());
        }
    }
}
