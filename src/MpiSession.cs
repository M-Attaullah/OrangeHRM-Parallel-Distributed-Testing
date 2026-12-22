using System.Runtime.InteropServices;
using System.Text;

namespace OrangePdc;

abstract class MpiSession : IDisposable
{
    public abstract int Rank { get; }
    public abstract int Size { get; }
    public abstract string Runtime { get; }
    public abstract void Send(int destination, int tag, string data);
    public abstract string Receive(int source, int tag);
    public abstract void Dispose();
    public static MpiSession Open(string[] args)
    {
#if WINDOWS_MPI
        return new WindowsMpi(args);
#else
        try { return new PosixMpi(); }
        catch (DllNotFoundException)
        { throw new InvalidOperationException("Build native/mpi_bridge.c and set LD_LIBRARY_PATH as described in README.md."); }
#endif
    }
}

#if WINDOWS_MPI
sealed class WindowsMpi : MpiSession
{
    readonly MPI.Environment mpi;
    readonly MPI.Intracommunicator comm;
    public WindowsMpi(string[] args) { mpi = new MPI.Environment(ref args); comm = MPI.Communicator.world; }
    public override int Rank => comm.Rank;
    public override int Size => comm.Size;
    public override string Runtime => "MPI.NET / MS-MPI";
    public override void Send(int destination, int tag, string data)
    {
        // Send length first, then payload on the next tag so the receiver can size its buffer.
        byte[] bytes = Encoding.UTF8.GetBytes(data);
        comm.Send(bytes.Length, destination, tag);
        if (bytes.Length > 0) comm.Send<byte>(bytes, destination, tag + 1);
    }
    public override string Receive(int source, int tag)
    {
        int count = comm.Receive<int>(source, tag);
        if (count < 0 || count > 2_000_000) throw new InvalidOperationException("Invalid MPI payload length.");
        byte[] bytes = new byte[count];
        if (count > 0) comm.Receive<byte>(source, tag + 1, ref bytes);
        return Encoding.UTF8.GetString(bytes);
    }
    public override void Dispose() => mpi.Dispose();
}
#else
sealed class PosixMpi : MpiSession
{
    const string Lib = "pdc_mpi";
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_init();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_rank();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_size();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_send(byte[] bytes, int count, int dest, int tag);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_length(int from, int tag);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_receive([Out] byte[] bytes, int count, int from, int tag);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int pdc_finalize();
    static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("Native MPI error " + rc); }
    public PosixMpi() => Check(pdc_init());
    public override int Rank => pdc_rank();
    public override int Size => pdc_size();
    public override string Runtime => "Native Open MPI via C bridge (Linux validation)";
    public override void Send(int destination, int tag, string data)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(data);
        Check(pdc_send(bytes, bytes.Length, destination, tag));
    }
    public override string Receive(int source, int tag)
    {
        int count = pdc_length(source, tag);
        if (count < 0 || count > 2_000_000) throw new InvalidOperationException("Invalid MPI payload length.");
        byte[] bytes = new byte[count];
        Check(pdc_receive(bytes, bytes.Length, source, tag));
        return Encoding.UTF8.GetString(bytes);
    }
    public override void Dispose() => Check(pdc_finalize());
}
#endif
