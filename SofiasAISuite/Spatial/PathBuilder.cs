using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Pathfinding;
using Pathfinding;
using UnityEngine;

namespace SofiasAISuite.Spatial
{
    public static class PathBuilder
    {
        /// <summary>
        /// Reconstructs a valid ForcedPath from WarhammerPathPlayer.CalculatedPath by walking
        /// WarhammerPathPlayerCell.ParentNode from the destination node back to the start node.
        /// </summary>
        public static ForcedPath? BuildCombatMovePath(BaseUnitEntity unit, CustomGridNodeBase targetNode, float maxMp)
        {
            if (unit?.MovementAgent == null || targetNode == null || maxMp <= 0.05f)
            {
                return null;
            }

            try
            {
                WarhammerPathPlayer path = PathfindingService.Instance.ConstructWhPlayerPath(
                    unit.MovementAgent,
                    unit.Position,
                    maxMp,
                    destination: null,
                    targetEntity: null,
                    ignoreThreateningAreaCost: false,
                    ignoreBlockers: false);

                PathfindingService.Instance.FindPath_Blocking(path, new PathfindingService.Options());
                if (path?.CalculatedPath == null)
                {
                    return null;
                }

                // Index cells by GraphNode for O(1) parent chain lookup
                var cellByNode = new Dictionary<GraphNode, WarhammerPathPlayerCell>();
                foreach (WarhammerPathPlayerCell cell in path.CalculatedPath)
                {
                    if (cell.Node != null)
                    {
                        cellByNode[cell.Node] = cell;
                    }
                }

                if (!cellByNode.TryGetValue(targetNode, out WarhammerPathPlayerCell cur))
                {
                    return null;
                }

                var points = new List<Vector3>();
                int guard = 0;
                while (guard++ < 64)
                {
                    points.Add(cur.Position);
                    if (cur.ParentNode == null || cur.ParentNode == cur.Node)
                    {
                        break;
                    }

                    if (!cellByNode.TryGetValue(cur.ParentNode, out cur))
                    {
                        break;
                    }
                }

                if (points.Count < 2)
                {
                    return null;
                }

                points.Reverse();
                return ForcedPath.Construct(points);
            }
            catch (Exception ex)
            {
                Main.Error($"PathBuilder.BuildCombatMovePath({unit.CharacterName})", ex);
                return null;
            }
        }
    }
}
