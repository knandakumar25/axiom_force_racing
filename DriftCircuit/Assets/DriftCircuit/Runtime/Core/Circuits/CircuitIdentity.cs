namespace DriftCircuit
{
    /// <summary>
    /// What stays the same about a circuit when its road is redesigned. The ID names record files,
    /// account documents and online rooms; the revision is the one the current layout uses.
    /// </summary>
    internal sealed class CircuitIdentity
    {
        internal readonly string Id, Name;
        internal readonly int Revision;
        internal readonly CourseDefinition.Cup Cup;

        /// <summary>Describes one circuit. Change the revision whenever its road or gates change.</summary>
        internal CircuitIdentity(string id, string name, int revision, CourseDefinition.Cup cup)
        {
            Id = id;
            Name = name;
            Revision = revision;
            Cup = cup;
        }

        internal static readonly CircuitIdentity Tokyo = new("little-tokyo-skyport", "Little Tokyo–Skyport", 2, CourseDefinition.Cup.City);
        internal static readonly CircuitIdentity Viaduct = new("concrete-wards-viaduct", "Concrete Wards Viaduct", 2, CourseDefinition.Cup.City);
        internal static readonly CircuitIdentity Docks = new("stratos-docks", "Stratos Docks", 2, CourseDefinition.Cup.City);
        internal static readonly CircuitIdentity Rustrail = new("rustrail-junction", "Rustrail Junction", 2, CourseDefinition.Cup.City);
        internal static readonly CircuitIdentity Foundry = new("foundry-forge", "Foundry Forge", 2, CourseDefinition.Cup.Skyline);
        internal static readonly CircuitIdentity CyberGrave = new("cyber-grave-circuit", "Cyber Grave Circuit", 3, CourseDefinition.Cup.Skyline);
        internal static readonly CircuitIdentity SpireHull = new("spire-outer-hull", "Spire Outer Hull", 2, CourseDefinition.Cup.Skyline);
        internal static readonly CircuitIdentity ApexDescent = new("apex-bastion-descent", "Apex Bastion Descent", 3, CourseDefinition.Cup.Skyline);
    }
}
