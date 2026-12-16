#import <UIKit/UIKit.h>
#import "UnityInterface.h"

typedef void (*RiseOnBootPicked)(long long, int);
static UIAlertController *riseOnBootAlert;
static long long riseOnBootOwner;
static BOOL riseOnBootPresenting;
static BOOL riseOnBootClosing;
static BOOL riseOnBootDismissing;
static void (^riseOnBootPicked)(void);
static void (^riseOnBootPending)(void);
static long long riseOnBootPendingOwner;

static void RiseOnBootClose() {
    if (!riseOnBootAlert || !riseOnBootClosing || riseOnBootPresenting || riseOnBootDismissing) return;
    riseOnBootDismissing = YES;
    [riseOnBootAlert dismissViewControllerAnimated:YES completion:^{
        riseOnBootAlert = nil; riseOnBootOwner = 0;
        riseOnBootClosing = NO; riseOnBootDismissing = NO;
        void (^picked)(void) = riseOnBootPicked;
        void (^pending)(void) = riseOnBootPending;
        riseOnBootPicked = nil; riseOnBootPending = nil; riseOnBootPendingOwner = 0;
        if (picked) picked();
        if (pending) pending();
    }];
}

extern "C" int RiseOnBootIsDark() {
    return UnityGetGLViewController().traitCollection.userInterfaceStyle == UIUserInterfaceStyleDark ? 1 : 0;
}

extern "C" void RiseOnBootShow(long long identifier, const char *title, const char *message, const char *first, const char *second, const char *third, int count, RiseOnBootPicked callback) {
    NSString *heading = title ? [NSString stringWithUTF8String:title] : @"";
    NSString *body = message ? [NSString stringWithUTF8String:message] : @"";
    NSMutableArray<NSString *> *labels = [NSMutableArray array];
    const char *values[] = {first, second, third};
    for (int index = 0; index < count && index < 3; ++index) [labels addObject:values[index] ? [NSString stringWithUTF8String:values[index]] : @""];
    dispatch_async(dispatch_get_main_queue(), ^{
        void (^show)(void) = ^{
            UIViewController *presenter = UnityGetGLViewController();
            if (riseOnBootAlert || count < 1 || count > 3 || UIApplication.sharedApplication.applicationState != UIApplicationStateActive || presenter.presentedViewController) { callback(identifier, -1); return; }
            riseOnBootOwner = identifier;
            riseOnBootAlert = [UIAlertController alertControllerWithTitle:heading message:body preferredStyle:UIAlertControllerStyleAlert];
            for (int index = 0; index < count; ++index) {
                [riseOnBootAlert addAction:[UIAlertAction actionWithTitle:labels[index] style:UIAlertActionStyleDefault handler:^(UIAlertAction *action) {
                    if (riseOnBootOwner != identifier || riseOnBootClosing) return;
                    riseOnBootClosing = YES;
                    riseOnBootPicked = ^{ callback(identifier, index); };
                    RiseOnBootClose();
                }]];
            }
            riseOnBootPresenting = YES;
            [presenter presentViewController:riseOnBootAlert animated:YES completion:^{
                riseOnBootPresenting = NO;
                RiseOnBootClose();
            }];
        };
        // A replacement waits only for the transition owned by this bridge.
        if (riseOnBootAlert && riseOnBootClosing && !riseOnBootPending) {
            riseOnBootPendingOwner = identifier; riseOnBootPending = [show copy];
        } else show();
    });
}
extern "C" void RiseOnBootDismiss(long long identifier) {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (riseOnBootPendingOwner == identifier) {
            riseOnBootPending = nil; riseOnBootPendingOwner = 0;
        }
        if (riseOnBootOwner != identifier) return;
        riseOnBootClosing = YES; riseOnBootPicked = nil;
        RiseOnBootClose();
    });
}
