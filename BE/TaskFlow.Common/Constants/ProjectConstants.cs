namespace TaskFlow.Common.Constants
{
    public static class ProjectConstants
    {
        // f12 Gate A Q1: the backfilled "Default" project always has id 1 -
        // M2 inserts it explicitly into the freshly created Projects table.
        // The PR2 -> PR3 compat routes bind to it. Names are not unique, so
        // the id, never the name, identifies it.
        public const long DefaultProjectId = 1;

        public const string DefaultProjectName = "Default";

        // f12 R5 / §7: Projects.Name varchar(100), Description varchar(1000).
        public const int NameMaxLength = 100;
        public const int DescriptionMaxLength = 1000;
    }
}
