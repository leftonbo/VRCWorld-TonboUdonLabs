using UdonSharp;
using UnityEngine;

namespace App
{
    [DefaultExecutionOrder(1000)]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchRotation : UdonSharpBehaviour
    {
        public UpdateDispatchBenchmark Benchmark;

        private void Update()
        {
            Benchmark.FinishUpdate();
        }
    }
}
