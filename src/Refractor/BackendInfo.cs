namespace Refractor;

/// <summary>A backend registered with a <see cref="Prism"/>. Registered is not the same as usable.</summary>
/// <param name="Id">The backend's id, for <see cref="Prism.Create"/> and <see cref="Prism.Acquire"/>.</param>
/// <param name="Name">The backend's name, such as "NVDA".</param>
/// <param name="Priority">Higher runs first in <see cref="Prism.CreateBest"/>.</param>
public sealed record BackendInfo(BackendId Id, string Name, int Priority);
