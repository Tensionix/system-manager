using System.Runtime.InteropServices;

namespace AudionSystemManager.Kits;

// Shell IFileOperation, with recycling explicitly required. No fallback to DeleteFile or rmdir.
internal static class AgentRecycle
{
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { }

    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(); void Unadvise(); void SetOperationFlags(uint flags);
        void SetProgressMessage(); void SetProgressDialog(); void SetProperties(); void SetOwnerWindow();
        void ApplyPropertiesToItem(); void ApplyPropertiesToItems(); void RenameItem(); void RenameItems();
        void MoveItem(); void MoveItems(); void CopyItem(); void CopyItems();
        void DeleteItem(IShellItem item, IntPtr progress);
        void DeleteItems(); void NewItem(); void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IShellItem item);

    internal static bool Move(string path)
    {
        bool moved=false;
        var thread=new Thread(()=>
        {
            IShellItem? item=null;
            IFileOperation? op=null;
            try
            {
                var clsid=new Guid("3AD05575-8857-4850-9277-11B85BDB8E09");
                op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid,true)!)!;
                var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                // RECYCLEONDELETE | EARLYFAILURE | NOERRORUI | SILENT | NOCONFIRMATION
                op.SetOperationFlags(0x00080000|0x00100000|0x0400|0x0004|0x0010);
                op.DeleteItem(item,IntPtr.Zero);
                op.PerformOperations();
                op.GetAnyOperationsAborted(out var aborted);
                moved=!aborted && !Path.Exists(path);
            }
            catch(Exception) { moved=false; }
            finally
            {
                if(item!=null) Marshal.ReleaseComObject(item);
                if(op!=null) Marshal.ReleaseComObject(op);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return moved;
    }
}
