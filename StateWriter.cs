namespace SqMusic;
// A single writer owns the disk; a newer snapshot supersedes queued older snapshots.
internal sealed class StateWriter(string path,Action<Exception>? report=null)
{
    private readonly object gate=new();
    private LibraryState? pending;
    private Task? worker;
    private Exception? lastError;
    internal void Enqueue(LibraryState snapshot)
    {
        lock(gate)
        {
            pending=snapshot;
            if(worker==null)worker=Task.Run(Drain);
        }
    }
    private void Drain()
    {
        while(true)
        {
            LibraryState snapshot;
            lock(gate)
            {
                if(pending==null){worker=null;return;}
                snapshot=pending;pending=null;
            }
            try{snapshot.SaveTo(path);lock(gate)lastError=null;}
            catch(Exception ex){lock(gate)lastError=ex;try{report?.Invoke(ex);}catch{}}
        }
    }
    internal Exception? Flush()
    {
        // Caller stops enqueueing before Flush; never dispatch synchronously from the worker.
        Task? task;lock(gate)task=worker;
        task?.GetAwaiter().GetResult();
        lock(gate)return lastError;
    }
}
