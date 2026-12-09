using System;
using System.Collections.Generic;
using System.Text;

namespace ark_app.Models;

public class CorpusDto { public int Id { get; set; } public string NameCorpus { get; set; } = ""; public string? Description { get; set; } }
public class CourseDto { public int Id { get; set; } public string NameCourse { get; set; } = ""; }
public class SpecializationDto
{
    public int Id { get; set; }
    public string CodeSpecialization { get; set; } = "";
    public string NameSpecialization { get; set; } = "";
    public string ShortName { get; set; } = "";
    // Удобное свойство для отображения в ComboBox
    public string DisplayName => $"{CodeSpecialization} - {NameSpecialization}";
}