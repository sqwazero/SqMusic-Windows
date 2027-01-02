using System.Windows.Media.Imaging;
namespace SqMusic;
// UI-thread LRU. Missing pictures are entries too, so no repeated probing while scrolling.
internal sealed class ArtworkCache
{
    private readonly LinkedList<Track> order=new();
    private readonly Dictionary<Track,LinkedListNode<Track>> nodes=new();
    internal int Count=>nodes.Count;
    internal void Touch(Track track)
    {
        if(!nodes.TryGetValue(track,out var node))return;
        order.Remove(node);order.AddLast(node);
    }
    internal void Remember(Track track,BitmapSource? image,int limit)
    {
        if(nodes.TryGetValue(track,out var existing))order.Remove(existing);
        nodes[track]=order.AddLast(track);
        track.Artwork=image;track.ArtworkLoaded=true;Trim(limit);
    }
    internal void Forget(Track track)
    {
        if(nodes.Remove(track,out var node))order.Remove(node);
        track.Artwork=null;track.ArtworkLoaded=false;
    }
    internal void Trim(int limit)
    {
        while(order.Count>Math.Max(0,limit))Forget(order.First!.Value);
    }
}
