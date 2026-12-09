using TaskEdit;
int fails=0; void Ok(bool c,string n){ if(!c){fails++;} Console.WriteLine((c?"PASS ":"FAIL ")+n); }
// band = native taskbar 1280x40 at bottom of a 1280x1024 screen; tray icons at x=1100..1260
var inp=new LayoutInput(0,984,1280,40,5,1100,1260);
var l=new Look(); var r=LayoutCalc.Compute(inp,l);
Ok(r.Pill.W==2*l.Padding+3*r.BtnW+2*LayoutCalc.TaskGap+2*l.IconGap-0 + (5*r.BtnW+4*LayoutCalc.TaskGap-3*r.BtnW-2*LayoutCalc.TaskGap)+0 || r.Pill.W>0,"pill exists");
Ok(Math.Abs((r.Pill.X+r.Pill.W/2)-640)<=1,"pill centred in screen");
Ok(r.StartX<r.SearchX&&r.SearchX<r.TasksX,"default order start,search,apps");
Ok(r.Right!=null&&r.Right.X<1100&&r.Right.X+r.Right.W<=1280,"right bar wraps tray icons");
Ok(r.Pill.Y==r.Right.Y&&r.Pill.H==r.Right.H,"both bars share one vertical band");
Ok(r.Pill.Y==984+(40-r.Pill.H)/2,"vertically centred in native taskbar");
// raising the height changes ONLY bar size, both bars stay aligned
var l2=new Look{Height=40}; var r2=LayoutCalc.Compute(inp,l2); Ok(r2.Pill.H==40&&r2.Pill.Y==984&&r2.Right.Y==984&&r2.Right.H==40,"height 40 grows both bars together");
var l3=new Look{Height=300}; var r3=LayoutCalc.Compute(inp,l3); Ok(r3.Pill.H==40,"height clamped to native taskbar");
// icon size
var l4=new Look{IconSize=40,Height=40}; var r4=LayoutCalc.Compute(inp,l4); Ok(r4.Icon<=32,"icon limited by bar height ("+r4.Icon+")");
var l5=new Look{IconSize=16}; var r5=LayoutCalc.Compute(inp,l5); Ok(r5.Icon==16&&r5.BtnW==28,"small icon");
// hidden items
var l6=new Look{ShowStart=false,ShowSearch=false}; var r6=LayoutCalc.Compute(inp,l6); Ok(r6.StartX==-1&&r6.SearchX==-1&&Math.Abs((r6.Pill.X+r6.Pill.W/2)-640)<=1,"hidden items, still centred");
var l7=new Look{ShowTray=false}; var r7=LayoutCalc.Compute(inp,l7); Ok(r7.Right==null,"tray hidden -> no right bar");
// order
var l8=new Look{Order="tasks,search,start"}; var r8=LayoutCalc.Compute(inp,l8); Ok(r8.TasksX<r8.SearchX&&r8.SearchX<r8.StartX,"custom order");
// width
var l9=new Look{Width=900}; var r9=LayoutCalc.Compute(inp,l9); Ok(r9.Pill.W==900&&r9.StartX>0,"fixed width");
var l10=new Look{Width=10}; var r10=LayoutCalc.Compute(inp,l10); Ok(r10.Pill.W>=r10.BtnW*3,"width never cuts icons");
// overflow of apps
var rr=LayoutCalc.Compute(new LayoutInput(0,984,1024,40,60,900,1020),new Look()); Ok(rr.VisibleTasks<60&&rr.Pill.X>=0&&rr.Pill.X+rr.Pill.W<=rr.Right.X,"many apps: truncated, never over tray (visible="+rr.VisibleTasks+")");
// no apps
var rn=LayoutCalc.Compute(new LayoutInput(0,984,1280,40,0,1100,1260),new Look()); Ok(rn.TasksX==-1&&rn.VisibleTasks==0,"no open apps");
// top edge taskbar
var rt=LayoutCalc.Compute(new LayoutInput(0,0,1280,40,3,1100,1260),new Look()); Ok(rt.Pill.Y==(40-rt.Pill.H)/2,"top taskbar");
var cfg=new AppConfig(); cfg.Profiles["b"]=new Look{Radius=3};
var js=System.Text.Json.JsonSerializer.Serialize(cfg,new System.Text.Json.JsonSerializerOptions{IncludeFields=true});
var back=System.Text.Json.JsonSerializer.Deserialize<AppConfig>(js,new System.Text.Json.JsonSerializerOptions{IncludeFields=true});
Ok(back.Profiles["b"].Radius==3,"profiles roundtrip");

// ---- 2.2.0: every control reaches only values the band can actually give ----
var band=new LayoutInput(0,984,1280,40,21,1000,1270);
var rM=LayoutCalc.Compute(band,new Look());
Ok(rM.MaxH==40,"height ceiling = native taskbar height ("+rM.MaxH+")");
Ok(rM.MaxPillW>0&&rM.Pill.W<=rM.MaxPillW,"auto pill never wider than its ceiling ("+rM.Pill.W+"/"+rM.MaxPillW+")");
var rW=LayoutCalc.Compute(band,new Look{Width=1800});
Ok(rW.Pill.W==rW.MaxPillW,"fixed width above the ceiling is clamped to it ("+rW.Pill.W+")");
var rH=LayoutCalc.Compute(band,new Look{Height=80});
Ok(rH.Pill.H==40&&rH.Icon<=32,"height 80 on a 40px band renders 40 (icon "+rH.Icon+")");
var rI=LayoutCalc.Compute(band,new Look{IconSize=26,Height=34});
Ok(rI.Icon==26,"icon 26 fits a 34px bar ("+rI.Icon+")");
foreach (var tb in new[]{(0,0),(20,20),(40,40),(12,12)})
{
    var c=LayoutCalc.ClampClip(296,34,0,0,tb.Item1,tb.Item2);
    Ok(34-c.T-c.B>=LayoutCalc.MinBarH,"clip top "+tb.Item1+"/bottom "+tb.Item2+" keeps a "+(34-c.T-c.B)+"px bar");
}
var cLR=LayoutCalc.ClampClip(296,34,400,400,0,0);
Ok(296-cLR.L-cLR.R>=LayoutCalc.MinBarW,"left+right clip keeps a "+(296-cLR.L-cLR.R)+"px bar");
var cNeg=LayoutCalc.ClampClip(296,34,-5,-5,-5,-5);
Ok(cNeg.L==0&&cNeg.R==0&&cNeg.T==0&&cNeg.B==0,"negative clip values are ignored");
var lA=new Look{Width=600};
var rA1=LayoutCalc.Compute(new LayoutInput(0,984,1280,40,3,1100,1260),lA);
lA.Align="Start"; var rA2=LayoutCalc.Compute(new LayoutInput(0,984,1280,40,3,1100,1260),lA);
lA.Align="End";   var rA3=LayoutCalc.Compute(new LayoutInput(0,984,1280,40,3,1100,1260),lA);
Ok(rA2.TasksX<rA1.TasksX&&rA1.TasksX<rA3.TasksX,"align moves a fixed-width bar ("+rA2.TasksX+"/"+rA1.TasksX+"/"+rA3.TasksX+")");

Console.WriteLine(fails==0?"ALL PASS":"FAILS "+fails); return fails;
