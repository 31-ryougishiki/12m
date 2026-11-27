using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
namespace ElymsPet {
 public sealed partial class KnowledgeGraphPanel {
  StackPanel fullscreenHeader;Window fullscreenWindow;Grid fullscreenStage;Canvas fullscreenOverlay;Button dismissDetails;
  bool fullDetailsVisible,positionQueued;
  System.Windows.Controls.Primitives.Thumb detailsGrip;Point? manualDetailsPosition;Size? manualDetailsSize;string manualDetailsKey="";
  const double DetailsDefaultWidth=640,DetailsDefaultHeight=900,DetailsMinWidth=360,DetailsMinHeight=320,DetailsEdgeBand=8;
  bool resizingDetails;int resizeHorizontal,resizeVertical;
  string DetailsKey {get{return ActiveDomain+"/"+architectureMode+"/"+journeyIndex+"/"+selected;}}
  UIElement CreateDetailsGrip(){detailsGrip=new System.Windows.Controls.Primitives.Thumb{Width=28,Height=28,Cursor=Cursors.SizeAll,ToolTip="拖动说明框",Visibility=Visibility.Collapsed};detailsGrip.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"Thumb\"><Border Background=\"Transparent\"><TextBlock Text=\"⠿\" FontSize=\"22\" Foreground=\"#5368B2\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/></Border></ControlTemplate>");detailsGrip.DragDelta+=delegate(object s,System.Windows.Controls.Primitives.DragDeltaEventArgs e){MoveDetails(e.HorizontalChange,e.VerticalChange);e.Handled=true;};return detailsGrip;}
  public void MoveDetails(double dx,double dy){if(!IsFullscreen||!detailFrame.IsVisible)return;manualDetailsKey=DetailsKey;manualDetailsPosition=new Point(Canvas.GetLeft(detailFrame)+dx,Canvas.GetTop(detailFrame)+dy);PositionFullscreenDetails();}
  public static Size DefaultDetailsSize(Size area){return new Size(Math.Min(DetailsDefaultWidth,Math.Max(1,area.Width-24)),Math.Min(DetailsDefaultHeight,Math.Max(1,area.Height-24)));}
  public static Rect ResizeDetailsRect(Rect start,int horizontal,int vertical,Point at,Size area){
   double minWidth=Math.Min(DetailsMinWidth,Math.Max(1,area.Width-24)),minHeight=Math.Min(DetailsMinHeight,Math.Max(1,area.Height-24));
   double left=start.Left,top=start.Top,right=start.Right,bottom=start.Bottom;
   if(horizontal<0)left=Math.Max(12,Math.Min(at.X,right-minWidth));else if(horizontal>0)right=Math.Min(area.Width-12,Math.Max(at.X,left+minWidth));
   if(vertical<0)top=Math.Max(12,Math.Min(at.Y,bottom-minHeight));else if(vertical>0)bottom=Math.Min(area.Height-12,Math.Max(at.Y,top+minHeight));
   return new Rect(left,top,Math.Max(1,right-left),Math.Max(1,bottom-top));
  }
  public bool ResizeDetails(int horizontal,int vertical,Point at){
   if(!IsFullscreen||fullscreenOverlay==null||!detailFrame.IsVisible)return false;
   double left=Canvas.GetLeft(detailFrame),top=Canvas.GetTop(detailFrame);if(double.IsNaN(left)||double.IsNaN(top))return false;
   var rect=ResizeDetailsRect(new Rect(left,top,detailFrame.ActualWidth,detailFrame.ActualHeight),horizontal,vertical,at,new Size(Math.Max(1,fullscreenOverlay.ActualWidth-18),Math.Max(1,fullscreenOverlay.ActualHeight-18)));
   manualDetailsKey=DetailsKey;manualDetailsPosition=rect.TopLeft;manualDetailsSize=rect.Size;PositionFullscreenDetails();return true;
  }
  static Cursor DetailsResizeCursor(int horizontal,int vertical){
   if(horizontal<0)return vertical<0?Cursors.SizeNWSE:vertical>0?Cursors.SizeNESW:Cursors.SizeWE;
   if(horizontal>0)return vertical<0?Cursors.SizeNESW:vertical>0?Cursors.SizeNWSE:Cursors.SizeWE;
   return vertical==0?null:Cursors.SizeNS;
  }
  static int DetailsEdge(double value,double size,double threshold){return value<=threshold?-1:value>=size-threshold?1:0;}
  void DetailsResizeStart(object sender,MouseButtonEventArgs e){
   if(!IsFullscreen||!detailFrame.IsVisible)return;
   var point=e.GetPosition(detailFrame);resizeHorizontal=DetailsEdge(point.X,detailFrame.ActualWidth,DetailsEdgeBand);resizeVertical=DetailsEdge(point.Y,detailFrame.ActualHeight,DetailsEdgeBand);
   if(resizeHorizontal==0&&resizeVertical==0)return;
   resizingDetails=true;detailFrame.Cursor=DetailsResizeCursor(resizeHorizontal,resizeVertical);detailFrame.CaptureMouse();e.Handled=true;
  }
  void DetailsResizeMove(object sender,MouseEventArgs e){
   if(!IsFullscreen||!detailFrame.IsVisible)return;
   if(resizingDetails){ResizeDetails(resizeHorizontal,resizeVertical,e.GetPosition(fullscreenOverlay));e.Handled=true;return;}
   var point=e.GetPosition(detailFrame);detailFrame.Cursor=DetailsResizeCursor(DetailsEdge(point.X,detailFrame.ActualWidth,DetailsEdgeBand),DetailsEdge(point.Y,detailFrame.ActualHeight,DetailsEdgeBand));
  }
  void DetailsResizeUp(object sender,MouseButtonEventArgs e){EndDetailsResize();}
  void DetailsResizeLost(object sender,MouseEventArgs e){EndDetailsResize();}
  void EndDetailsResize(){if(!resizingDetails)return;resizingDetails=false;if(detailFrame.IsMouseCaptured)detailFrame.ReleaseMouseCapture();}
  void AttachDetailsResize(){detailFrame.PreviewMouseLeftButtonDown+=DetailsResizeStart;detailFrame.PreviewMouseMove+=DetailsResizeMove;detailFrame.PreviewMouseLeftButtonUp+=DetailsResizeUp;detailFrame.LostMouseCapture+=DetailsResizeLost;}
  void DetachDetailsResize(){detailFrame.PreviewMouseLeftButtonDown-=DetailsResizeStart;detailFrame.PreviewMouseMove-=DetailsResizeMove;detailFrame.PreviewMouseLeftButtonUp-=DetailsResizeUp;detailFrame.LostMouseCapture-=DetailsResizeLost;}
  public static Rect ClampDetails(Point at,Size card,Size area){double w=Math.Min(card.Width,Math.Max(1,area.Width-24)),h=Math.Min(card.Height,Math.Max(1,area.Height-24));return new Rect(Math.Max(12,Math.Min(at.X,area.Width-12-w)),Math.Max(12,Math.Min(at.Y,area.Height-12-h)),w,h);}
  public bool IsFullscreen {get{return fullscreenWindow!=null;}}
  Window LearningOwner {get{return fullscreenWindow??Window.GetWindow(Root);}}
  public void EnterFullscreen(){EnterFullscreen(false);}
  void EnterFullscreen(bool diagramOnly){
   if(disposed||IsFullscreen)return;
   var owner=Window.GetWindow(Root);if(owner==null)return;
   var previousScale=scale.ScaleX;
   var previousPan=new Vector(architecturePan.X,architecturePan.Y);
   var previousScroll=new Point(viewport.HorizontalOffset,viewport.VerticalOffset);
   string previousModule=architectureModule;
   var window=new Window{Owner=owner,Title="曳尔沐 · 全屏学习",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=Theme.Brush("#F2F4FA"),ShowInTaskbar=false,UseLayoutRounding=true};
   var bounds=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(owner).Handle).Bounds;var source=PresentationSource.FromVisual(owner);var matrix=source==null?Matrix.Identity:source.CompositionTarget.TransformFromDevice;var origin=matrix.Transform(new Point(bounds.Left,bounds.Top));var size=matrix.Transform(new Vector(bounds.Width,bounds.Height));window.Left=origin.X;window.Top=origin.Y;window.Width=size.X;window.Height=size.Y;
   fullscreenWindow=window;detailsGrip.Visibility=Visibility.Visible;manualDetailsPosition=null;manualDetailsSize=null;detailsBody.MaxHeight=double.PositiveInfinity;AttachDetailsResize();fullDetailsVisible=Selected()!=null||SelectedModule()!=null;
   var layout=new Grid();layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});layout.RowDefinitions.Add(new RowDefinition());layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var toolbar=new DockPanel{Margin=new Thickness(14,12,14,12)};var exit=EditAction("退出全屏 · Esc",ExitFullscreen);DockPanel.SetDock(exit,Dock.Right);toolbar.Children.Add(exit);var reset=EditAction("定位当前节点",delegate{manualDetailsPosition=null;CenterSelected();fullDetailsVisible=true;RequestFullscreenPosition();});DockPanel.SetDock(reset,Dock.Right);toolbar.Children.Add(reset);var title=Text("",22,"#28324A");title.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=heading});title.TextTrimming=TextTrimming.CharacterEllipsis;title.TextWrapping=TextWrapping.NoWrap;toolbar.Children.Add(title);fullscreenHeader=new StackPanel();fullscreenHeader.Children.Add(toolbar);graphArea.Children.Remove(studyTools);studyTools.Margin=new Thickness(14,0,14,8);fullscreenHeader.Children.Add(studyTools);graphArea.Children.Remove(architectureBar);architectureBar.Margin=new Thickness(14,0,14,8);fullscreenHeader.Children.Add(architectureBar);graphArea.Children.Remove(graphEditResultsHost);graphEditResultsHost.Margin=new Thickness(14,0,14,0);fullscreenHeader.Children.Add(graphEditResultsHost);layout.Children.Add(fullscreenHeader);
   fullscreenStage=new Grid{ClipToBounds=true,Margin=new Thickness(14,0,14,0),Background=canvas.Background};Grid.SetRow(fullscreenStage,1);layout.Children.Add(fullscreenStage);
   graphFrame.Children.Remove(viewport);body.Children.Remove(detailFrame);viewport.Height=double.NaN;fullscreenStage.Children.Add(viewport);
   fullscreenOverlay=new Canvas();Grid.SetRowSpan(fullscreenOverlay,3);Panel.SetZIndex(fullscreenOverlay,10);layout.Children.Add(fullscreenOverlay);detailFrame.Margin=new Thickness(0);detailFrame.BorderBrush=Theme.Brush("#5368B2");detailFrame.BorderThickness=new Thickness(2);fullscreenOverlay.Children.Add(detailFrame);dismissDetails.Visibility=Visibility.Visible;
   var footer=new StackPanel{Margin=new Thickness(14,8,14,8)};
   if(diagramOnly){
    fullscreenHeader.Visibility=Visibility.Collapsed;
    fullDetailsVisible=false;
    footer.Children.Add(Ui.Row(EditAction("复位",FitOverview),EditAction("退出全屏 · Esc",ExitFullscreen),Text(OverviewHint,12,"#687794")));
   }else{
    var hint=Text("",12,"#687794");hint.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=graphGestureHint});footer.Children.Add(hint);
    var message=Text("",12,"#687794");message.SetBinding(TextBlock.TextProperty,new Binding("Text"){Source=status});footer.Children.Add(message);
   }
   Grid.SetRow(footer,2);layout.Children.Add(footer);
   var control=owner as ControlWindow;window.Content=new ReadingZoom(window,layout,control==null?1:control.ReadingView.Factor,delegate(double value){if(control!=null)control.ReadingView.SetFactor(value);RequestFullscreenPosition();});
   window.PreviewKeyDown+=FullscreenKey;window.PreviewMouseDown+=FullscreenOutsideClick;window.Closed+=FullscreenClosed;viewport.ScrollChanged+=FullscreenScroll;fullscreenStage.SizeChanged+=FullscreenSize;
   if(diagramOnly)window.Closed+=delegate{
    if(disposed||!IsArchitectureOverview)return;
    scale.ScaleX=scale.ScaleY=previousScale;
    bool same=previousModule==architectureModule;
    architecturePan.X=same?previousPan.X:0;architecturePan.Y=same?previousPan.Y:0;
    viewport.UpdateLayout();
    viewport.ScrollToHorizontalOffset(same?previousScroll.X:0);
    viewport.ScrollToVerticalOffset(same?previousScroll.Y:0);
   };
   GraphCopyText.Enable(window,OverviewPointerSource);
   window.Show();window.UpdateLayout();
   if(diagramOnly)FitOverview();else CenterSelected();
   RequestFullscreenPosition();
  }
  void FullscreenKey(object sender,KeyEventArgs e){if(e.Key==Key.Escape||e.Key==Key.F11){ExitFullscreen();e.Handled=true;}}
  static bool Within(DependencyObject source,DependencyObject ancestor){
   for(var current=source;current!=null;current=current is Visual?VisualTreeHelper.GetParent(current):LogicalTreeHelper.GetParent(current))if(current==ancestor)return true;
   return false;
  }
  void FullscreenOutsideClick(object sender,MouseButtonEventArgs e){
   if(e.ChangedButton==MouseButton.Right)return;
   var source=e.OriginalSource as DependencyObject;
   if(Within(source,detailFrame))return;
   // Only the graph node area dismisses the callout; the consultation bar, toolbar and footer stay usable.
   if(!Within(source,fullscreenStage))return;
   fullDetailsVisible=false;PositionFullscreenDetails();
  }
  void FullscreenScroll(object sender,ScrollChangedEventArgs e){RequestFullscreenPosition();}
  void FullscreenSize(object sender,SizeChangedEventArgs e){RequestFullscreenPosition();}
  public void ExitFullscreen(){if(fullscreenWindow!=null)fullscreenWindow.Close();}
  void FullscreenClosed(object sender,EventArgs e){
   var window=(Window)sender;window.Closed-=FullscreenClosed;window.PreviewKeyDown-=FullscreenKey;window.PreviewMouseDown-=FullscreenOutsideClick;viewport.ScrollChanged-=FullscreenScroll;fullscreenStage.SizeChanged-=FullscreenSize;
   DetachDetailsResize();EndDetailsResize();detailFrame.Cursor=null;detailsBody.MaxHeight=650;
   double x=(viewport.HorizontalOffset+viewport.ViewportWidth/2)/scale.ScaleX,y=(viewport.VerticalOffset+viewport.ViewportHeight/2)/scale.ScaleY;
   fullscreenHeader.Children.Remove(graphEditResultsHost);graphArea.Children.Insert(0,graphEditResultsHost);graphEditResultsHost.Margin=new Thickness(0);fullscreenHeader.Children.Remove(architectureBar);graphArea.Children.Insert(0,architectureBar);architectureBar.Margin=new Thickness(0,0,0,10);fullscreenHeader.Children.Remove(studyTools);graphArea.Children.Insert(0,studyTools);studyTools.Margin=new Thickness(0,0,0,12);fullscreenHeader=null;fullscreenOverlay.Children.Remove(detailFrame);var overlayParent=fullscreenOverlay.Parent as Panel;if(overlayParent!=null)overlayParent.Children.Remove(fullscreenOverlay);fullscreenStage.Children.Remove(viewport);fullscreenWindow=null;fullscreenOverlay=null;fullscreenStage=null;
   viewport.Height=540;graphFrame.Children.Insert(0,viewport);body.Children.Add(detailFrame);detailFrame.Width=double.NaN;detailFrame.Height=double.NaN;detailFrame.Visibility=Visibility.Visible;detailFrame.BorderBrush=Theme.Brush("#8996B5");detailFrame.BorderThickness=new Thickness(1);dismissDetails.Visibility=Visibility.Collapsed;detailsGrip.Visibility=Visibility.Collapsed;manualDetailsPosition=null;manualDetailsSize=null;resizingDetails=false;ArrangeBody(((FrameworkElement)Root).ActualWidth>=1100);
   if(!disposed){((FrameworkElement)Root).UpdateLayout();viewport.ScrollToHorizontalOffset(Math.Max(0,x*scale.ScaleX-viewport.ViewportWidth/2));viewport.ScrollToVerticalOffset(Math.Max(0,y*scale.ScaleY-viewport.ViewportHeight/2));}
  }
  void RequestFullscreenPosition(){
   if(!IsFullscreen||positionQueued||disposed||canvas.Dispatcher.HasShutdownStarted)return;positionQueued=true;
   canvas.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{positionQueued=false;if(!disposed)PositionFullscreenDetails();}));
  }
  void PositionFullscreenDetails(){
   if(!IsFullscreen)return;
   var node=scene==null?null:scene.Nodes.Find(delegate(GraphNodePlacement p){return p.Item.Id==selected;});
   double width=fullscreenOverlay.ActualWidth-18,height=fullscreenOverlay.ActualHeight-18;
   if(!fullDetailsVisible||node==null||width<100||height<100){detailFrame.Visibility=Visibility.Hidden;return;}
   if(manualDetailsKey!=DetailsKey)manualDetailsPosition=null;
   if(manualDetailsPosition.HasValue){var moved=ClampDetails(manualDetailsPosition.Value,manualDetailsSize??new Size(DetailsDefaultWidth,DetailsDefaultHeight),new Size(width,height));manualDetailsPosition=moved.TopLeft;detailFrame.Width=moved.Width;detailFrame.Height=moved.Height;Canvas.SetLeft(detailFrame,moved.X);Canvas.SetTop(detailFrame,moved.Y);detailFrame.Visibility=Visibility.Visible;return;}
   Point start=canvas.TranslatePoint(new Point(node.X,node.Y),fullscreenOverlay),end=canvas.TranslatePoint(new Point(node.X+KnowledgeGraphLayout.NodeWidth,node.Y+KnowledgeGraphLayout.NodeHeight),fullscreenOverlay);
   var anchor=new Rect(start,end);if(!anchor.IntersectsWith(new Rect(0,0,width,height))){detailFrame.Visibility=Visibility.Hidden;return;}
   Size card=manualDetailsSize.HasValue?manualDetailsSize.Value:DefaultDetailsSize(new Size(width,height));Rect place=PlaceDetails(anchor,card,new Size(width,height));
   detailFrame.Width=place.Width;detailFrame.Height=place.Height;Canvas.SetLeft(detailFrame,place.X);Canvas.SetTop(detailFrame,place.Y);detailFrame.Visibility=Visibility.Visible;
  }
  public static Rect PlaceDetails(Rect node,Size card,Size area){
   const double gap=18,pad=12;double w=Math.Min(card.Width,Math.Max(1,area.Width-2*pad)),h=Math.Min(card.Height,Math.Max(1,area.Height-2*pad));
   double x=node.Right+gap,y=node.Top;
   if(x+w>area.Width-pad){if(node.Left-gap-w>=pad)x=node.Left-gap-w;else if(node.Bottom+gap+h<=area.Height-pad){x=node.Left;y=node.Bottom+gap;}else if(node.Top-gap-h>=pad){x=node.Left;y=node.Top-gap-h;}}
   x=Math.Max(pad,Math.Min(x,area.Width-pad-w));y=Math.Max(pad,Math.Min(y,area.Height-pad-h));return new Rect(x,y,w,h);
  }
 }
}
