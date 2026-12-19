using UdonSharp;

namespace App
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchTickItem : UdonSharpBehaviour
    {
        public int Count;

        public void Tick()
        {
            Count++;
        }
    }
}
