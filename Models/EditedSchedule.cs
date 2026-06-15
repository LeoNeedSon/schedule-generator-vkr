using System.Collections.Generic;
using System.Linq;

public class EditedSchedule
{
    // group → week → day → pair
    public Dictionary<string, List<List<List<string>>>> GroupSchedules { get; set; }
        = new();

    // Нормализация структуры
    public void Normalize()
    {
        foreach (var group in GroupSchedules.Keys.ToList())
        {
            var weeks = GroupSchedules[group];

            while (weeks.Count < 2)
                weeks.Add(new List<List<string>>());

            for (int w = 0; w < 2; w++)
            {
                while (weeks[w].Count < 6)
                    weeks[w].Add(new List<string>());

                for (int d = 0; d < 6; d++)
                {
                    while (weeks[w][d].Count < 7)
                        weeks[w][d].Add("");
                }
            }
        }
    }

    public bool IsValid()
    {
        return GroupSchedules != null &&
               GroupSchedules.All(g =>
                   g.Value.Count == 2 &&
                   g.Value.All(w =>
                       w.Count == 6 &&
                       w.All(d => d.Count == 7)));
    }
}