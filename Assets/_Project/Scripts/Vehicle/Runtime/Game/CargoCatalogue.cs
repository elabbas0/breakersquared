using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>How a load is stacked on the bed.</summary>
    public enum CargoShape { Planks, Drums, Bags, Crates, Logs, Pipes, Beams, Generator, SmallCrates, Sacks, Cases, Tools }

    /// <summary>One kind of load: what it is called, what it weighs, what it is worth, and what it looks like on the truck.</summary>
    public sealed class CargoType
    {
        public readonly string Name;
        public readonly float Kg;
        /// <summary>Pay against the going rate (1 = ordinary freight). Awkward and urgent loads pay more.</summary>
        public readonly float Value;
        public readonly CargoShape Shape;
        public readonly Color Colour;

        public CargoType(string name, float kg, float value, CargoShape shape, Color colour)
        {
            Name = name; Kg = kg; Value = value; Shape = shape; Colour = colour;
        }
    }

    /// <summary>
    /// What each truck is given to carry. A truck is offered the loads it is built for: the flatbed takes general
    /// freight, the heavy eight-wheeler takes what nothing else can move, the station wagon takes what is light and
    /// wanted quickly.
    /// </summary>
    public static class CargoCatalogue
    {
        private static readonly CargoType[] Forilla =
        {
            new CargoType("SAWN TIMBER", 5200f, 1.00f, CargoShape.Planks, new Color(0.62f, 0.47f, 0.28f)),
            new CargoType("FUEL DRUMS", 3800f, 1.25f, CargoShape.Drums, new Color(0.10f, 0.22f, 0.36f)),
            new CargoType("CEMENT", 6000f, 1.10f, CargoShape.Bags, new Color(0.60f, 0.59f, 0.55f)),
            new CargoType("MACHINE PARTS", 4400f, 1.35f, CargoShape.Crates, new Color(0.50f, 0.40f, 0.26f)),
        };

        private static readonly CargoType[] Grog =
        {
            new CargoType("LOG LENGTHS", 9200f, 1.30f, CargoShape.Logs, new Color(0.33f, 0.23f, 0.14f)),
            new CargoType("DRILL PIPE", 8400f, 1.45f, CargoShape.Pipes, new Color(0.20f, 0.21f, 0.23f)),
            new CargoType("BRIDGE SECTION", 10500f, 1.80f, CargoShape.Beams, new Color(0.45f, 0.17f, 0.10f)),
            new CargoType("GENERATOR SET", 7600f, 1.60f, CargoShape.Generator, new Color(0.16f, 0.27f, 0.17f)),
        };

        private static readonly CargoType[] Banz =
        {
            new CargoType("MEDICAL SUPPLIES", 340f, 0.85f, CargoShape.SmallCrates, new Color(0.86f, 0.86f, 0.82f)),
            new CargoType("FOOD AND MAIL", 430f, 0.60f, CargoShape.Sacks, new Color(0.55f, 0.47f, 0.33f)),
            new CargoType("SURVEY GEAR", 300f, 0.75f, CargoShape.Cases, new Color(0.26f, 0.30f, 0.18f)),
            new CargoType("TOOLS AND SPARES", 520f, 0.70f, CargoShape.Tools, new Color(0.55f, 0.10f, 0.08f)),
        };

        /// <summary>The loads for a truck, by the name on it.</summary>
        public static CargoType[] For(string truckName)
        {
            string n = (truckName ?? "").ToUpperInvariant();
            return n.Contains("GROG") ? Grog : n.Contains("BANZ") ? Banz : Forilla;
        }
    }
}
