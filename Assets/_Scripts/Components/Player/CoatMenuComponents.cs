using Unity.Entities;

// On the player. Enabled while the coat menu is opening, open or closing; CoatMenuController flips it.
public struct CoatMenuOpen : IComponentData, IEnableableComponent { }
