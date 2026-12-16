// Gives the Mac a second display with two pixels to a point for as long as this runs, so the build check can try a
// Retina display and a desktop of two displays. It uses CoreGraphics' virtual display classes, which Apple does not
// document, so the classes are looked up by name and a Mac that lacks them just reports that.
// usage: virtual-display <width in points> <height in points>
#import <Cocoa/Cocoa.h>
#import <CoreGraphics/CoreGraphics.h>

@interface CGVirtualDisplayMode : NSObject
- (instancetype)initWithWidth:(NSUInteger)width height:(NSUInteger)height refreshRate:(CGFloat)refreshRate;
@end

@interface CGVirtualDisplaySettings : NSObject
@property(retain, nonatomic) NSArray *modes;
@property(nonatomic) unsigned int hiDPI;
@end

@interface CGVirtualDisplayDescriptor : NSObject
@property(retain, nonatomic) dispatch_queue_t queue;
@property(retain, nonatomic) NSString *name;
@property(nonatomic) unsigned int maxPixelsWide;
@property(nonatomic) unsigned int maxPixelsHigh;
@property(nonatomic) CGSize sizeInMillimeters;
@property(nonatomic) unsigned int serialNum;
@property(nonatomic) unsigned int productID;
@property(nonatomic) unsigned int vendorID;
@end

@interface CGVirtualDisplay : NSObject
@property(readonly, nonatomic) unsigned int displayID;
- (instancetype)initWithDescriptor:(CGVirtualDisplayDescriptor *)descriptor;
- (BOOL)applySettings:(CGVirtualDisplaySettings *)settings;
@end

int main(int argc, const char *argv[]) {
    @autoreleasepool {
        unsigned int width = argc > 1 ? (unsigned int)atoi(argv[1]) : 1280;
        unsigned int height = argc > 2 ? (unsigned int)atoi(argv[2]) : 800;

        Class descriptorClass = NSClassFromString(@"CGVirtualDisplayDescriptor");
        Class displayClass = NSClassFromString(@"CGVirtualDisplay");
        Class settingsClass = NSClassFromString(@"CGVirtualDisplaySettings");
        Class modeClass = NSClassFromString(@"CGVirtualDisplayMode");

        if (descriptorClass == Nil || displayClass == Nil || settingsClass == Nil || modeClass == Nil) {
            fprintf(stderr, "This macOS has no virtual display classes\n");
            return 1;
        }

        CGVirtualDisplayDescriptor *descriptor = [[descriptorClass alloc] init];
        descriptor.queue = dispatch_get_main_queue();
        descriptor.name = @"ShareX test display";
        descriptor.maxPixelsWide = width * 2;
        descriptor.maxPixelsHigh = height * 2;
        // About 220 pixels to the inch, as on a MacBook
        descriptor.sizeInMillimeters = CGSizeMake(width * 2 * 25.4 / 220, height * 2 * 25.4 / 220);
        descriptor.productID = 0x5358;
        descriptor.vendorID = 0x5358;
        descriptor.serialNum = 1;

        CGVirtualDisplay *display = [[displayClass alloc] initWithDescriptor:descriptor];

        if (display == nil) {
            fprintf(stderr, "macOS made no virtual display\n");
            return 1;
        }

        CGVirtualDisplayMode *mode = [[modeClass alloc] initWithWidth:width height:height refreshRate:60];
        CGVirtualDisplaySettings *settings = [[settingsClass alloc] init];
        settings.hiDPI = 1;
        settings.modes = @[mode];

        if (![display applySettings:settings]) {
            fprintf(stderr, "macOS refused the display's settings\n");
            return 1;
        }

        printf("display %u\n", display.displayID);
        fflush(stdout);
        [[NSRunLoop mainRunLoop] run];
    }

    return 0;
}
