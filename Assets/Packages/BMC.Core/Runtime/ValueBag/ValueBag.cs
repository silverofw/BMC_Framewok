using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace BMC.Core
{
    public class ValueBag
    {
        public Dictionary<int, ValueInst> Dic = new();
        public void Add(int index, long value)
        {
            if (Dic.TryGetValue(index, out var inst))
            {
                inst.value += value;
            }
            else
            {
                Dic.Add(index, new ValueInst(index, value));
            }
        }
        public List<ValueInst> getValues()
        {
            return new List<ValueInst>(Dic.Values);
        }

        public void loadValues(List<ValueInst> values)
        {
            Dic.Clear();
            if (values == null) return;
            foreach (var inst in values)
            {
                // 資料裡同一個 index 出現兩次時以後面那筆為準，不再丟例外讓整包讀不進來
                if (inst != null) Dic[inst.index] = inst;
            }
        }

        public bool GetB(int index)
        {
            if (Dic.TryGetValue(index, out var inst))
            {
                return inst.value == 1;
            }
            else
            {
                return false;
            }
        }
        /// <summary>
        /// 沒資料給0
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public long GetV(int index)
        {
            if (Dic.TryGetValue(index, out var inst))
            {
                return inst.value;
            }
            else
            {
                return 0;
            }
        }

        public long GetV(ValueType valueType)
        {
            return GetV((int)valueType);
        }

        public void SetV(int index, long value)
        {
            if(value == 0)
            {
                Dic.Remove(index);
                return;
            }

            if (Dic.TryGetValue(index, out var inst))
            {
                inst.value = value;
            }
            else
            {
                Add(index, value);
            }
        }

        public void SetV(ValueType valueType, long value)
        {
            SetV((int)valueType, value);
        }
    }
}