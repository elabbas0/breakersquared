using Breaker.Net;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The key board by the hut door: a hook for each vehicle in the yard, each with its ring. Take one and that
    /// vehicle is yours; take another and the first goes back on its hook.
    /// </summary>
    public sealed class KeyBoard : MonoBehaviour
    {
        [Tooltip("The key rings, one for each name.")]
        public Transform[] Rings = new Transform[0];
        [Tooltip("The vehicle each ring belongs to, by the name on it (FORILLA, GROG, BANZ).")]
        public string[] Names = new string[0];

        private NetVehicle[] _vehicles;

        private void Awake()
        {
            CrewKeys.Required = true;
        }

        private void Start()
        {
            NetVehicle[] all = FindObjectsByType<NetVehicle>(FindObjectsSortMode.None);
            _vehicles = new NetVehicle[Rings.Length];
            for (int i = 0; i < Rings.Length && i < Names.Length; i++)
            {
                if (Rings[i] == null) continue;
                foreach (NetVehicle v in all)
                    if (v.DisplayName.ToUpperInvariant().Contains(Names[i].ToUpperInvariant())) _vehicles[i] = v;
                if (_vehicles[i] == null) { Rings[i].gameObject.SetActive(false); continue; }
                int index = i;
                WorldUse use = Rings[i].gameObject.AddComponent<WorldUse>();
                use.Range = 2.2f;
                use.Label = () => $"TAKE THE KEYS  ·  {Names[index]}";
                use.Use = () => Take(index);
            }
            CrewKeys.Changed += Show;
        }

        private void OnDestroy()
        {
            CrewKeys.Changed -= Show;
        }

        private void Take(int index)
        {
            CrewKeys.Take(_vehicles[index]);
            bool scout = CrewKeys.Scout;
            if (scout) DriverVoice.Say("driver.keys.scout", "The scout car. I find the way, then.", 3f);
            else DriverVoice.Say("driver.keys." + Names[index].ToLowerInvariant(), $"{Names[index]}. Right.", 3f);
        }

        /// <summary>A ring that has been taken is not on its hook.</summary>
        private void Show()
        {
            for (int i = 0; i < Rings.Length; i++)
                if (Rings[i] != null && _vehicles[i] != null) Rings[i].gameObject.SetActive(CrewKeys.Mine != _vehicles[i]);
        }

        private void Update()
        {
            if (Controls.Fob.Pressed && CrewKeys.Mine != null) CrewKeys.Find();
        }
    }
}
