using UdonSharp;

namespace App
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchGatedItem : UdonSharpBehaviour
    {
        public bool Running;
        public int Count;

        private void Update()
        {
            if (!Running) return;
            Count++;
        }
    }
}
