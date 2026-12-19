using UdonSharp;

namespace App
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchItem : UdonSharpBehaviour
    {
        public int Count;

        private void Update()
        {
            Count++;
        }
    }
}
