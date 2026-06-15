using System.Collections.Generic;

public class TeacherAvailabilityUploadModel
{
    public string TeacherName { get; set; }

    // week → day → pair
    public List<List<List<int>>> Availability { get; set; }
}