#import <XCTest/XCTest.h>
@interface ProbeTests : XCTestCase
@end
@implementation ProbeTests
- (void)choose:(NSString*)button expected:(NSString*)expected args:(NSArray*)args {
  XCUIApplication *app=[[XCUIApplication alloc] init]; app.launchArguments=args; [app launch];
  XCTAssertTrue([app.alerts[@"Startup error"] waitForExistenceWithTimeout:10]);
  XCTAssertTrue(app.alerts.buttons[@"Retry"].exists); XCTAssertTrue(app.alerts.buttons[@"Continue"].exists); XCTAssertTrue(app.alerts.buttons[@"Skip"].exists);
  if ([args containsObject:@"theme"]) [NSThread sleepForTimeInterval:2];
  XCTAttachment *shot=[XCTAttachment attachmentWithScreenshot:app.screenshot]; shot.lifetime=XCTAttachmentLifetimeKeepAlways; [self addAttachment:shot];
  [app.alerts.buttons[button] tap];
  NSPredicate *predicate=[NSPredicate predicateWithFormat:@"label == %@",expected];
  XCTNSPredicateExpectation *settled=[[XCTNSPredicateExpectation alloc] initWithPredicate:predicate object:app.staticTexts[@"status"]];
  XCTAssertEqual([XCTWaiter waitForExpectations:@[settled] timeout:5],XCTWaiterResultCompleted);
  XCTAssertFalse(app.alerts[@"Startup error"].exists); [app terminate];
}
- (void)revision:(NSString*)arg {
  XCUIApplication *app=[[XCUIApplication alloc] init]; app.launchArguments=@[arg]; [app launch];
  if (![arg isEqualToString:@"early-revision"]) XCTAssertTrue([app.alerts[@"Startup error"] waitForExistenceWithTimeout:10]);
  XCTAssertTrue([app.alerts[@"Revised error"] waitForExistenceWithTimeout:8],@"Revising an open group must replace the native dialog");
  XCTAttachment *shot=[XCTAttachment attachmentWithScreenshot:app.screenshot];shot.lifetime=XCTAttachmentLifetimeKeepAlways;[self addAttachment:shot];
  NSLog(@"BOOT revision status=%@",app.staticTexts[@"status"].label);
  [app.alerts[@"Revised error"].buttons[@"Retry"] tap];
  NSPredicate *predicate=[NSPredicate predicateWithFormat:@"label == 'OWNER=124 INDEX=0'"];
  XCTNSPredicateExpectation *settled=[[XCTNSPredicateExpectation alloc] initWithPredicate:predicate object:app.staticTexts[@"status"]];
  XCTAssertEqual([XCTWaiter waitForExpectations:@[settled] timeout:5],XCTWaiterResultCompleted);
  XCTAssertEqual(app.alerts.count,0);
  [app terminate];
}
- (void)testImmediateRevision { [self revision:@"revision"]; }
- (void)testRevisionDuringPresentation { [self revision:@"early-revision"]; }
- (void)testPendingRevisionCanBeReplaced {
  XCUIApplication *app=[[XCUIApplication alloc] init]; app.launchArguments=@[@"chain"]; [app launch];
  XCTAssertTrue([app.alerts[@"Latest error"] waitForExistenceWithTimeout:10]);
  XCTAssertEqual(app.alerts.count,1);
  [app.alerts[@"Latest error"].buttons[@"Retry"] tap];
  NSPredicate *predicate=[NSPredicate predicateWithFormat:@"label == 'OWNER=125 INDEX=0'"];
  XCTNSPredicateExpectation *settled=[[XCTNSPredicateExpectation alloc] initWithPredicate:predicate object:app.staticTexts[@"status"]];
  XCTAssertEqual([XCTWaiter waitForExpectations:@[settled] timeout:5],XCTWaiterResultCompleted);
  XCTAssertEqual(app.alerts.count,0); [app terminate];
}
- (void)testPendingRevisionCanBeCanceled {
  XCUIApplication *app=[[XCUIApplication alloc] init]; app.launchArguments=@[@"cancel-pending"]; [app launch];
  XCTAssertTrue([app.alerts[@"Startup error"] waitForExistenceWithTimeout:10]);
  NSPredicate *predicate=[NSPredicate predicateWithFormat:@"label == 'CANCELED'"];
  XCTNSPredicateExpectation *settled=[[XCTNSPredicateExpectation alloc] initWithPredicate:predicate object:app.staticTexts[@"status"]];
  XCTAssertEqual([XCTWaiter waitForExpectations:@[settled] timeout:8],XCTWaiterResultCompleted);
  XCTAssertTrue([app.alerts[@"Startup error"] waitForNonExistenceWithTimeout:5]);
  XCTAssertEqual(app.alerts.count,0); XCTAssertEqualObjects(app.staticTexts[@"status"].label,@"CANCELED");
  [app terminate];
}
- (void)testDelayedRevisionControl { [self revision:@"delayed-revision"]; }
- (void)testRetryLight { [self choose:@"Retry" expected:@"PICKED=0 dark=0" args:@[]]; }
- (void)testContinueDark { [self choose:@"Continue" expected:@"PICKED=1 dark=1" args:@[@"dark"]]; }
- (void)testSkipAfterLiveThemeChange { [self choose:@"Skip" expected:@"PICKED=2 dark=1" args:@[@"theme"]]; }
- (void)testCancelWithoutChoice {
  XCUIApplication *app=[[XCUIApplication alloc] init]; app.launchArguments=@[@"cancel"]; [app launch];
  XCTAssertTrue([app.alerts[@"Startup error"] waitForExistenceWithTimeout:10]);
  NSPredicate *predicate=[NSPredicate predicateWithFormat:@"label == 'CANCELED'"];
  XCTNSPredicateExpectation *settled=[[XCTNSPredicateExpectation alloc] initWithPredicate:predicate object:app.staticTexts[@"status"]];
  XCTAssertEqual([XCTWaiter waitForExpectations:@[settled] timeout:8],XCTWaiterResultCompleted);
  XCTAssertFalse(app.alerts[@"Startup error"].exists); [app terminate];
}
@end
