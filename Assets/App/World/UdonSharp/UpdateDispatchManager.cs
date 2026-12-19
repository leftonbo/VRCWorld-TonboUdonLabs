using UdonSharp;

namespace App
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UpdateDispatchManager : UdonSharpBehaviour
    {
        public bool UseInlineCounters;
        public int ActiveCount;
        public UpdateDispatchTickItem[] ActiveItems = new UpdateDispatchTickItem[512];
        public int[] InlineCounts = new int[512];
        private int[] _activeIds = new int[512];
        private int[] _slots = new int[512];

        public void Register(int id, UpdateDispatchTickItem item)
        {
            _slots[id] = ActiveCount;
            _activeIds[ActiveCount] = id;
            ActiveItems[ActiveCount] = item;
            ActiveCount++;
        }

        public void Unregister(int id)
        {
            int slot = _slots[id];
            ActiveCount--;
            int movedId = _activeIds[ActiveCount];
            _slots[movedId] = slot;
            _activeIds[slot] = movedId;
            ActiveItems[slot] = ActiveItems[ActiveCount];
            ActiveItems[ActiveCount] = null;
        }

        private void Update()
        {
            int count = ActiveCount;
            if (UseInlineCounters)
            {
                for (int i = 0; i < count; i++) InlineCounts[i]++;
                return;
            }

            for (int i = 0; i < count; i++) ActiveItems[i].Tick();
        }
    }
}
