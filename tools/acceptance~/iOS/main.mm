#import <UIKit/UIKit.h>
extern "C" void RiseOnBootShow(long long,const char*,const char*,const char*,const char*,const char*,int,void(*)(long long,int));
extern "C" void RiseOnBootDismiss(long long);
extern "C" int RiseOnBootIsDark();
static UIViewController *controller;
static UILabel *status;
UIViewController *UnityGetGLViewController(void) { return controller; }
static void Picked(long long owner,int index) {
  NSLog(@"BOOT owner=%lld index=%d",owner,index);
  status.text=owner >= 124 ? [NSString stringWithFormat:@"OWNER=%lld INDEX=%d",owner,index] : [NSString stringWithFormat:@"PICKED=%d dark=%d",index,RiseOnBootIsDark()];

}
@interface ProbeDelegate : UIResponder <UIApplicationDelegate>
@property(strong,nonatomic) UIWindow *window;
@end
@implementation ProbeDelegate
- (BOOL)application:(UIApplication*)app didFinishLaunchingWithOptions:(NSDictionary*)options {
  self.window=[[UIWindow alloc] initWithFrame:UIScreen.mainScreen.bounds];
  controller=[UIViewController new]; controller.view.backgroundColor=UIColor.systemBackgroundColor;
  self.window.rootViewController=controller; [self.window makeKeyAndVisible];
  status=[[UILabel alloc] initWithFrame:CGRectMake(20,120,360,80)]; status.text=@"Waiting"; status.accessibilityIdentifier=@"status";
  [controller.view addSubview:status];
  NSArray *args=NSProcessInfo.processInfo.arguments;
  if ([args containsObject:@"dark"]) self.window.overrideUserInterfaceStyle=UIUserInterfaceStyleDark;
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW,500*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
    RiseOnBootShow(123,"Startup error","Check your connection and try again.","Retry","Continue","Skip",3,Picked);
    if ([args containsObject:@"early-revision"]) {
      RiseOnBootDismiss(123);
      RiseOnBootShow(124,"Revised error","Replaced during presentation.","Retry",NULL,NULL,1,Picked);
    }
    if ([args containsObject:@"revision"] || [args containsObject:@"delayed-revision"] || [args containsObject:@"chain"] || [args containsObject:@"cancel-pending"]) {
      dispatch_after(dispatch_time(DISPATCH_TIME_NOW,2000*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
        RiseOnBootDismiss(123);
        int delay=[args containsObject:@"delayed-revision"] ? 800 : 0;
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW,delay*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
          RiseOnBootShow(124,"Revised error","A second failure joined the group.","Retry",NULL,NULL,1,Picked);
          if ([args containsObject:@"chain"] || [args containsObject:@"cancel-pending"]) {
            RiseOnBootDismiss(124);
            if ([args containsObject:@"chain"]) RiseOnBootShow(125,"Latest error","A third failure joined the group.","Retry",NULL,NULL,1,Picked);
            else status.text=@"CANCELED";
          }
          RiseOnBootDismiss(123);
          if ([args containsObject:@"chain"]) RiseOnBootDismiss(124);
        });
      });
    }
    if ([args containsObject:@"cancel"]) dispatch_after(dispatch_time(DISPATCH_TIME_NOW,5000*NSEC_PER_MSEC),dispatch_get_main_queue(),^{ RiseOnBootDismiss(123); status.text=@"CANCELED"; });
    if ([args containsObject:@"theme"]) dispatch_after(dispatch_time(DISPATCH_TIME_NOW,1200*NSEC_PER_MSEC),dispatch_get_main_queue(),^{ self.window.overrideUserInterfaceStyle=UIUserInterfaceStyleDark; });
  });
  return YES;
}
@end
int main(int argc,char **argv) { @autoreleasepool { return UIApplicationMain(argc,argv,nil,NSStringFromClass(ProbeDelegate.class)); } }
