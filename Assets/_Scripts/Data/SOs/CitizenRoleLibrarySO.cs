using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "_CitizenRoleLibrary", menuName = "Stitch Punk/AI/Citizen Role Library")]
public class CitizenRoleLibrarySO : ScriptableObject
{
    [Tooltip("A citizen's Citizen.roleIndex is an index into this list. Append only.")]
    public List<CitizenRoleSO> roles = new List<CitizenRoleSO>();
}
