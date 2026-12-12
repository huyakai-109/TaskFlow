namespace TaskFlow.BusinessLogic.Dtos.Projects
{
    public class ProjectUpdateReqDto
    {
        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public Guid? Version { get; set; }
    }
}
