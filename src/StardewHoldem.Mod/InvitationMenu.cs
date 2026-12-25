using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewHoldem.Core;
using StardewModdingAPI;
using StardewValley;

namespace StardewHoldem;

internal sealed partial class TableMenu
{
    private const int PageSize = 8;
    private bool inviting;
    private int invitePage;
    private double refreshAt, noticeUntil;
    private string notice = "";
    private List<VillagerInvitationService.Candidate> candidates = new();
    private int InvitePages => Math.Max(1,(candidates.Count + PageSize - 1) / PageSize);

    internal void InviteNotice(string text)
    {
        notice = text;
        noticeUntil = elapsed + 3;
    }

    private void OpenInvites()
    {
        if (!Context.IsMainPlayer || mod.State is not { } v ||
            (v.Actor >= 0 && v.Players[v.Actor].Id == mod.LocalId)) return;
        history = settings = false;
        inviting = true;
        invitePage = 0;
        ClearInput();
        RefreshInvites();
    }

    private void ChangeInvitePage(int delta)
    {
        invitePage = Math.Clamp(invitePage+delta,0,InvitePages-1);
        actions.Clear();
        focus = -1;
    }

    private void RefreshInvites()
    {
        var next = mod.Candidates();
        if (!next.SequenceEqual(candidates)) { actions.Clear(); focus = -1; }
        candidates = next;
        invitePage = Math.Min(invitePage, InvitePages-1);
        refreshAt = elapsed+1;
    }

    private void InvitePanel(SpriteBatch b, TableView v)
    {
        Panel(b,36,46,1048,648,new Color(38,29,38),Rim);
        Text(b,T("inviteMenu"),175,93,225,Gold,1.18f);
        Text(b,T("seated")+"  "+v.Players.Length+"/6",475,93,255,Paper);
        Text(b,T("spots")+"  "+mod.Slots,881,93,320,Gold);
        Fill(b,62,128,994,2,Rim);
        int start = invitePage*PageSize;
        for (int i=0;i<PageSize && start+i<candidates.Count;i++)
        {
            var row = candidates[start+i];
            NPC npc = row.Person;
            int x = 60 + (i%2)*508, y = 144 + (i/2)*103;
            bool cancel = row.State == "invited";
            bool available = row.State == "free";
            bool enabled = cancel || (available && mod.Slots>0 && Game1.timeOfDay<2500);
            Panel(b,x,y,492,97,available || cancel ? Pine : new Color(49,44,46),cancel ? Gold : Wood);
            if (npc.Portrait is {Width: >=64, Height: >=64} portrait)
                b.Draw(portrait,R(x+14,y+16,64,64),new Rectangle(0,0,64,64),Color.White);
            else b.Draw(mod.Suits,R(x+24,y+26,43,43),Suit(0),Gold);
            Text(b,npc.displayName,x+185,y+33,200,Paper);
            Text(b,row.Place,x+185,y+65,202,new Color(173,213,190),.85f);
            Text(b,T(row.State),x+385,enabled ? y+22 : y+49,174,available || cancel ? Gold : Paper,.86f);
            if (enabled)
            {
                Button(b,T(cancel?"revoke":"invite"),x+303,y+37,163,46,() =>
                {
                    mod.Invite(npc,cancel);
                    if (!cancel) invitePage = 0;
                    RefreshInvites();
                },!cancel);
            }
        }
        if (candidates.Count==0) Text(b,T("noCandidates"),560,338,820,Paper);
        string message = elapsed < noticeUntil ? notice : Game1.timeOfDay >= 2500 ? T("closed") :
            mod.Slots==0 ? T("full") : v.Phase==Street.Waiting ? T("inviteNow") : T("inviteNext");
        Text(b,message,560,578,966,Gold,.96f);
        Button(b,"<",65,608,84,60,()=>ChangeInvitePage(-1));
        Text(b,$"{invitePage+1} / {InvitePages}",236,638,140,Paper);
        Button(b,">",323,608,84,60,()=>ChangeInvitePage(1));
        Button(b,T("back"),758,608,292,60,Back);
    }
}
