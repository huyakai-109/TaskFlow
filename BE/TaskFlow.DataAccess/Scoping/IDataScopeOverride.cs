namespace TaskFlow.DataAccess.Scoping
{
    // f12 §4.2: for work that has no HTTP request to read the caller from.
    // A Quartz job declares RunAsSystem() inside the scope it creates; the
    // presence hub declares RunAsUser(caller) per invocation. An explicit
    // override always wins over the request's claims.
    public interface IDataScopeOverride
    {
        void RunAsSystem();

        void RunAsUser(long userId);
    }
}
