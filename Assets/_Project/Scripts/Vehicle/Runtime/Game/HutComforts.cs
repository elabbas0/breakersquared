using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What the hut has for the crew: tea at the table, stew on the stove, a flask and sandwiches to take along.
    /// The builder leaves a marker for each (children named Tea, Stew, Flask, Sandwiches, Stove); this makes them
    /// things that can be used.
    /// </summary>
    public sealed class HutComforts : MonoBehaviour
    {
        private void Start()
        {
            Make("Tea", "DRINK TEA", () => PlayerNeeds.Instance?.DrinkTea());
            Make("Stew", "EAT SOME STEW", () => PlayerNeeds.Instance?.EatStew());
            Make("Flask", "TAKE A FLASK OF TEA", () => PlayerNeeds.Instance?.TakeFlask());
            Make("Sandwiches", "TAKE SANDWICHES", () => PlayerNeeds.Instance?.TakeSandwiches());
            Transform stove = transform.Find("Stove");
            if (stove != null && PlayerNeeds.Instance != null) PlayerNeeds.Instance.Stove(stove);
        }

        private void Make(string child, string label, System.Action use)
        {
            Transform t = transform.Find(child);
            if (t == null) return;
            WorldUse u = t.gameObject.AddComponent<WorldUse>();
            u.Range = 2.4f;
            u.Label = () => label;
            u.Use = use;
            u.Available = () => PlayerNeeds.Instance != null;
        }
    }
}
