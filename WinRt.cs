using System;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage.Streams;

// Windows Runtime işlemlerini System.Runtime.WindowsRuntime'a ihtiyaç duymadan Task olarak bekler.
static class WinRt {
    public static Task<T> Await<T>(IAsyncOperation<T> operation) {
        var done = new TaskCompletionSource<T>();
        operation.Completed = delegate(IAsyncOperation<T> op, AsyncStatus state) {
            try {
                if (state == AsyncStatus.Completed) done.TrySetResult(op.GetResults());
                else if (state == AsyncStatus.Error) done.TrySetException(op.ErrorCode ?? new Exception("Windows işlemi başarısız oldu."));
                else done.TrySetCanceled();
            } catch (Exception ex) { done.TrySetException(ex); }
        };
        return done.Task;
    }

    public static Task Await(IAsyncAction action) {
        var done = new TaskCompletionSource<bool>();
        action.Completed = delegate(IAsyncAction op, AsyncStatus state) {
            try {
                if (state == AsyncStatus.Completed) { op.GetResults(); done.TrySetResult(true); }
                else if (state == AsyncStatus.Error) done.TrySetException(op.ErrorCode ?? new Exception("Windows işlemi başarısız oldu."));
                else done.TrySetCanceled();
            } catch (Exception ex) { done.TrySetException(ex); }
        };
        return done.Task;
    }

    public static async Task<byte[]> ReadAll(IRandomAccessStream stream) {
        uint size = (uint)stream.Size;
        using (IInputStream input = stream.GetInputStreamAt(0))
        using (DataReader reader = new DataReader(input)) {
            IAsyncOperation<uint> load = reader.LoadAsync(size);
            uint read = await Await(load);
            byte[] data = new byte[read];
            reader.ReadBytes(data);
            return data;
        }
    }
}
