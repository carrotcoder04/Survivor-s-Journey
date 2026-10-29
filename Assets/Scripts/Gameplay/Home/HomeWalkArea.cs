using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Home
{
    /// <summary>
    /// Vùng đi được của map Home: hợp của các hình chữ nhật (toạ độ local của object này), vẽ bằng Gizmos để chỉnh tay.
    /// Di chuyển bằng phím thì trượt dọc mép; chạm để đi thì tìm đường A* trên lưới phủ các hình chữ nhật.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeWalkArea : MonoBehaviour
    {
        [SerializeField] private Rect[] areas = new Rect[0];
        [SerializeField, Min(0.02f)] private float cellSize = 0.08f;

        private static readonly Vector2Int[] Neighbours =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        private bool[,] _grid;
        private Rect _bounds;

        public Rect[] Areas
        {
            get => areas;
            set
            {
                areas = value ?? new Rect[0];
                _grid = null;
            }
        }

        public bool Contains(Vector2 worldPoint)
        {
            Vector2 local = transform.InverseTransformPoint(worldPoint);
            foreach (Rect area in areas)
            {
                if (area.Contains(local))
                    return true;
            }

            return false;
        }

        /// <summary>Điểm đến sau khi đi từ <paramref name="from"/> một đoạn <paramref name="delta"/>, trượt theo trục khi chạm mép.</summary>
        public Vector2 Move(Vector2 from, Vector2 delta)
        {
            Vector2 target = from + delta;
            if (Contains(target))
                return target;

            Vector2 horizontal = from + new Vector2(delta.x, 0f);
            if (delta.x != 0f && Contains(horizontal))
                return horizontal;

            Vector2 vertical = from + new Vector2(0f, delta.y);
            if (delta.y != 0f && Contains(vertical))
                return vertical;

            return from;
        }

        /// <summary>Điểm đi được gần <paramref name="worldPoint"/> nhất (trên mép hình chữ nhật gần nhất).</summary>
        public Vector2 ClosestPoint(Vector2 worldPoint)
        {
            if (Contains(worldPoint) || areas.Length == 0)
                return worldPoint;

            Vector2 local = transform.InverseTransformPoint(worldPoint);
            Vector2 best = local;
            float bestDistance = float.MaxValue;
            foreach (Rect area in areas)
            {
                // Lùi vào trong một chút để điểm chắc chắn nằm trong vùng.
                Vector2 point = new Vector2(
                    Mathf.Clamp(local.x, area.xMin + 0.01f, area.xMax - 0.01f),
                    Mathf.Clamp(local.y, area.yMin + 0.01f, area.yMax - 0.01f));
                float distance = (point - local).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = point;
                }
            }

            return transform.TransformPoint(best);
        }

        /// <summary>Đường đi (toạ độ world, không gồm điểm xuất phát). False nếu không tới được.</summary>
        public bool FindPath(Vector2 from, Vector2 to, List<Vector2> path)
        {
            path.Clear();
            to = ClosestPoint(to);
            if (HasLineOfSight(from, to))
            {
                path.Add(to);
                return true;
            }

            EnsureGrid();
            Vector2Int start = ToCell(ClosestPoint(from));
            Vector2Int goal = ToCell(to);
            if (!IsWalkable(start) || !IsWalkable(goal))
                return false;

            var cells = new List<Vector2Int>();
            if (!AStar(start, goal, cells))
                return false;

            var points = new List<Vector2>(cells.Count + 1);
            foreach (Vector2Int cell in cells)
                points.Add(ToWorld(cell));
            points.Add(to);

            // Từ mỗi điểm nhảy tới điểm xa nhất còn nhìn thẳng được, đường đi bớt zíc zắc.
            Vector2 current = from;
            int next = 0;
            while (next < points.Count)
            {
                int farthest = next;
                for (int index = points.Count - 1; index > next; index--)
                {
                    if (HasLineOfSight(current, points[index]))
                    {
                        farthest = index;
                        break;
                    }
                }

                current = points[farthest];
                path.Add(current);
                next = farthest + 1;
            }

            return true;
        }

        private bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            float distance = Vector2.Distance(from, to);
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance / (cellSize * 0.5f)));
            for (int step = 1; step <= steps; step++)
            {
                if (!Contains(Vector2.Lerp(from, to, step / (float)steps)))
                    return false;
            }

            return true;
        }

        private bool AStar(Vector2Int start, Vector2Int goal, List<Vector2Int> result)
        {
            var open = new List<Vector2Int> { start };
            var cameFrom = new Dictionary<Vector2Int, Vector2Int>();
            var cost = new Dictionary<Vector2Int, float> { [start] = 0f };
            var closed = new HashSet<Vector2Int>();

            while (open.Count > 0)
            {
                int bestIndex = 0;
                float bestScore = float.MaxValue;
                for (int index = 0; index < open.Count; index++)
                {
                    float score = cost[open[index]] + Vector2Int.Distance(open[index], goal);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIndex = index;
                    }
                }

                Vector2Int cell = open[bestIndex];
                open.RemoveAt(bestIndex);
                if (cell == goal)
                {
                    for (Vector2Int step = goal; step != start; step = cameFrom[step])
                        result.Add(step);
                    result.Reverse();
                    return true;
                }

                closed.Add(cell);
                foreach (Vector2Int offset in Neighbours)
                {
                    Vector2Int next = cell + offset;
                    if (closed.Contains(next) || !IsWalkable(next))
                        continue;

                    // Không cắt chéo qua góc tường.
                    if (offset.x != 0 && offset.y != 0
                        && (!IsWalkable(new Vector2Int(next.x, cell.y)) || !IsWalkable(new Vector2Int(cell.x, next.y))))
                        continue;

                    float nextCost = cost[cell] + (offset.x != 0 && offset.y != 0 ? 1.4142f : 1f);
                    if (cost.TryGetValue(next, out float known) && known <= nextCost)
                        continue;

                    cost[next] = nextCost;
                    cameFrom[next] = cell;
                    if (!open.Contains(next))
                        open.Add(next);
                }
            }

            return false;
        }

        private void EnsureGrid()
        {
            if (_grid != null)
                return;

            _bounds = areas.Length > 0 ? areas[0] : new Rect();
            foreach (Rect area in areas)
                _bounds = Rect.MinMaxRect(
                    Mathf.Min(_bounds.xMin, area.xMin), Mathf.Min(_bounds.yMin, area.yMin),
                    Mathf.Max(_bounds.xMax, area.xMax), Mathf.Max(_bounds.yMax, area.yMax));

            int width = Mathf.Max(1, Mathf.CeilToInt(_bounds.width / cellSize));
            int height = Mathf.Max(1, Mathf.CeilToInt(_bounds.height / cellSize));
            _grid = new bool[width, height];
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                    _grid[x, y] = Contains(ToWorld(new Vector2Int(x, y)));
            }
        }

        private bool IsWalkable(Vector2Int cell)
            => cell.x >= 0 && cell.y >= 0 && cell.x < _grid.GetLength(0) && cell.y < _grid.GetLength(1) && _grid[cell.x, cell.y];

        private Vector2Int ToCell(Vector2 worldPoint)
        {
            Vector2 local = (Vector2)transform.InverseTransformPoint(worldPoint) - _bounds.min;
            return new Vector2Int(Mathf.FloorToInt(local.x / cellSize), Mathf.FloorToInt(local.y / cellSize));
        }

        private Vector2 ToWorld(Vector2Int cell)
            => transform.TransformPoint(_bounds.min + new Vector2((cell.x + 0.5f) * cellSize, (cell.y + 0.5f) * cellSize));

        private void OnValidate()
        {
            _grid = null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            foreach (Rect area in areas)
                Gizmos.DrawWireCube(area.center, area.size);
        }
    }
}
