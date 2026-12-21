using UnityEngine;

namespace BMC.Update.Event
{
	internal class UniEventDriver : MonoBehaviour
	{
		void Update()
		{
			UniEvent.Update();
		}
	}
}