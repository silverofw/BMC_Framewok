using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;


namespace BMC.UI
{

    public class SliderControl : MonoBehaviour
    {
        public int page = 5;
        public Scrollbar scrollbar;
        public ScrollRect scrollRect;
        public RectTransform rootContent;
        public RectTransform content;

        private float mTargetValue;
        private bool mNeedMove;

        private const float SMOOTH_TIME = 0.2f;

        private float mMoveSpeed = 0f;

        public System.Action<int> action;

        public void Start()
        {
            content.sizeDelta = new Vector2(rootContent.rect.width * page, content.sizeDelta.y);
        }

        public void OnPointerDown()
        {
            mNeedMove = false;
        }

        public void OnPointerUp()
        {
            float dis = 999;
            mTargetValue = 0;
            var index = 0;
            for (int i = 0; i < page; i++)
            {
                var target = 1.0f / (page - 1) * i;
                var curDis = Mathf.Abs(scrollbar.value - target);
                if (curDis > dis)
                {
                    break;
                }
                dis = curDis;
                mTargetValue = target;
                index = i;
            }

            action?.Invoke(index);
            mNeedMove = true;
            mMoveSpeed = 0f;
        }

        // Update is called once per frame
        void Update()
        {
            if (mNeedMove)
            {
                if (Mathf.Abs(scrollbar.value - mTargetValue) < 0.0001f)
                {
                    scrollbar.value = mTargetValue;
                    mNeedMove = false;
                    return;
                }
                scrollbar.value = Mathf.SmoothDamp(scrollbar.value, mTargetValue, ref mMoveSpeed, SMOOTH_TIME);
            }
        }

        public void OnButtonClick(int value)
        {
            mTargetValue = 1.0f / (page - 1) * (value - 1);
            mNeedMove = true;

            action?.Invoke(value);
        }
    }
}
