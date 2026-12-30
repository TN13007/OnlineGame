using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Authored weapon-definition catalog. It validates type identity and provides lookup;
/// it does not create, own or manage runtime Nodes.
/// </summary>
[GlobalClass]
public partial class WeaponCatalog : Resource
{
    [Export]
    public Godot.Collections.Array<WeaponDefinition> Definitions { get; set; } = new();

    public bool TryGetByItemId(string itemId, out WeaponDefinition? definition)
    {
        if (!string.IsNullOrWhiteSpace(itemId))
        {
            foreach (WeaponDefinition candidate in Definitions)
            {
                if (candidate is not null
                    && string.Equals(candidate.ItemId, itemId, StringComparison.Ordinal))
                {
                    definition = candidate;
                    return true;
                }
            }
        }

        definition = null;
        return false;
    }

    public bool TryValidate(out string error)
    {
        if (Definitions.Count == 0)
        {
            error = "WeaponCatalog must contain at least one definition.";
            return false;
        }

        HashSet<string> itemIds = new(StringComparer.Ordinal);
        for (int index = 0; index < Definitions.Count; index++)
        {
            WeaponDefinition? definition = Definitions[index];
            if (definition is null)
            {
                error = $"WeaponCatalog definition at index {index} is null.";
                return false;
            }

            if (!definition.TryValidate(out string definitionError))
            {
                error = $"WeaponCatalog definition '{definition.ItemId}' is invalid: {definitionError}";
                return false;
            }

            if (!itemIds.Add(definition.ItemId))
            {
                error = $"WeaponCatalog contains duplicate ItemId '{definition.ItemId}'.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }
}
