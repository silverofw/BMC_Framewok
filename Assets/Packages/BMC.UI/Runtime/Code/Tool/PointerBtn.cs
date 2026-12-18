using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine;


namespace BMC.UI
{

    public class PointerBtn : UIPanel
    {
        [SerializeField] private EventTrigger trigger;
        [SerializeField] private GameObject send;

        public UnityAction<BaseEventData> down;
        public UnityAction<BaseEventData> up;

        public UnityAction<BaseEventData> click;
        public UnityAction<BaseEventData> enter;
        public UnityAction<BaseEventData> exit;

        public UnityAction<BaseEventData> beginDrag;
        public UnityAction<BaseEventData> drag;
        public UnityAction<BaseEventData> endDrag;

        private bool isDrag;

        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {

            trigger.triggers.Clear();

            var entry = new EventTrigger.Entry() { eventID = EventTriggerType.PointerClick };
            entry.callback.AddListener(onClick);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.PointerDown };
            entry.callback.AddListener(onDown);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.PointerUp };
            entry.callback.AddListener(onUp);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.PointerEnter };
            entry.callback.AddListener(onEnter);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.PointerExit };
            entry.callback.AddListener(onExit);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.BeginDrag };
            entry.callback.AddListener(onBeginDrag);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.Drag };
            entry.callback.AddListener(onDrag);
            trigger.triggers.Add(entry);

            entry = new() { eventID = EventTriggerType.EndDrag };
            entry.callback.AddListener(onEndDrag);
            trigger.triggers.Add(entry);
        }

        public void clear()
        {
            click = null;
            enter = null;
            exit = null;

            beginDrag = null;
            drag = null;
            endDrag = null;
        }

        void onDown(BaseEventData eventData)
        {
            down?.Invoke(eventData);
        }
        void onUp(BaseEventData eventData)
        {
            up?.Invoke(eventData);
        }
        void onClick(BaseEventData eventData) 
        {
            if (isDrag)
                return;
            click?.Invoke(eventData);
        }
        void onEnter(BaseEventData eventData)
        {
            enter?.Invoke(eventData);
        }
        void onExit(BaseEventData eventData)
        {
            exit?.Invoke(eventData);
        }
        void onBeginDrag(BaseEventData eventData)
        {
            isDrag = true;
            beginDrag?.Invoke(eventData);

            // 傳遞 PointerEventData
            if(send != null)
                ExecuteEvents.Execute(send, eventData, ExecuteEvents.beginDragHandler);
        }
        void onDrag(BaseEventData eventData)
        {
            drag?.Invoke(eventData);

            // 傳遞 PointerEventData
            if (send != null)
                ExecuteEvents.Execute(send, eventData, ExecuteEvents.dragHandler);
        }
        void onEndDrag(BaseEventData eventData)
        {
            isDrag = false;
            endDrag?.Invoke(eventData);

            // 傳遞 PointerEventData
            if (send != null)
                ExecuteEvents.Execute(send, eventData, ExecuteEvents.endDragHandler);
        }
    }
}
