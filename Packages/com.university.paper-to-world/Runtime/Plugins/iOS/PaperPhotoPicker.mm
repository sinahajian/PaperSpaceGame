#import <UIKit/UIKit.h>
#import <PhotosUI/PhotosUI.h>
#import <ImageIO/ImageIO.h>
#import <AVFoundation/AVFoundation.h>
extern "C" UIViewController* UnityGetGLViewController();
extern "C" void UnitySendMessage(const char*, const char*, const char*);

@interface PTWPhotoDelegate : NSObject <PHPickerViewControllerDelegate, UIImagePickerControllerDelegate, UINavigationControllerDelegate>
@property(nonatomic, copy) NSString* receiver;
@end
static PTWPhotoDelegate* activePicker;

@implementation PTWPhotoDelegate
- (void)send:(NSString*)message {
    UnitySendMessage(self.receiver.UTF8String, "OnPhotoPicked", message.UTF8String);
    activePicker = nil;
}
- (void)imagePickerControllerDidCancel:(UIImagePickerController*)picker {
    [picker dismissViewControllerAnimated:YES completion:^{ [self send:@"cancel:"]; }];
}
- (void)imagePickerController:(UIImagePickerController*)picker didFinishPickingMediaWithInfo:(NSDictionary<UIImagePickerControllerInfoKey, id>*)info {
    UIImage* original = info[UIImagePickerControllerOriginalImage];
    // Keep the captured still, not a Unity webcam frame. Rasterize its orientation before import.
    [picker dismissViewControllerAnimated:YES completion:^{
        if (!original || original.size.width <= 0 || original.size.height <= 0) {
            [self send:@"error:The camera did not return a photo."]; return;
        }
        dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
            @autoreleasepool {
                CGFloat longest = MAX(original.size.width, original.size.height);
                CGFloat scale = MIN(1.0, 2048.0 / longest);
                CGSize size = CGSizeMake(MAX(1, round(original.size.width * scale)), MAX(1, round(original.size.height * scale)));
                UIGraphicsImageRendererFormat* format = [UIGraphicsImageRendererFormat defaultFormat];
                format.scale = 1;
                format.opaque = YES;
                UIGraphicsImageRenderer* renderer = [[UIGraphicsImageRenderer alloc] initWithSize:size format:format];
                UIImage* normalized = [renderer imageWithActions:^(UIGraphicsImageRendererContext* context) {
                    [original drawInRect:CGRectMake(0, 0, size.width, size.height)];
                }];
                NSData* data = UIImagePNGRepresentation(normalized);
                NSString* path = [NSTemporaryDirectory() stringByAppendingPathComponent:@"paper-to-world-camera.png"];
                BOOL success = data && [data writeToFile:path atomically:YES];
                dispatch_async(dispatch_get_main_queue(), ^{
                    [self send:success ? [@"ok:" stringByAppendingString:path] : @"error:Could not save the captured photo."];
                });
            }
        });
    }];
}
- (void)picker:(PHPickerViewController*)picker didFinishPicking:(NSArray<PHPickerResult*>*)results {
    [picker dismissViewControllerAnimated:YES completion:nil];
    if (results.count == 0) { [self send:@"cancel:"]; return; }
    NSItemProvider* provider = results.firstObject.itemProvider;
    if (![provider hasItemConformingToTypeIdentifier:@"public.image"]) {
        [self send:@"error:This item is not a supported image."]; return;
    }
    [provider loadFileRepresentationForTypeIdentifier:@"public.image" completionHandler:^(NSURL* url, NSError* error) {
        // Decode a bounded thumbnail directly from the original file, applying EXIF orientation.
        CGImageSourceRef source = url ? CGImageSourceCreateWithURL((__bridge CFURLRef)url, NULL) : NULL;
        NSDictionary* options = @{(NSString*)kCGImageSourceCreateThumbnailFromImageAlways: @YES,
            (NSString*)kCGImageSourceThumbnailMaxPixelSize: @2048,
            (NSString*)kCGImageSourceCreateThumbnailWithTransform: @YES};
        CGImageRef image = source ? CGImageSourceCreateThumbnailAtIndex(source, 0, (__bridge CFDictionaryRef)options) : NULL;
        if (source) CFRelease(source);
        NSData* data = image ? UIImagePNGRepresentation([UIImage imageWithCGImage:image]) : nil;
        if (image) CGImageRelease(image);
        NSString* path = [NSTemporaryDirectory() stringByAppendingPathComponent:@"paper-to-world-photo.png"];
        BOOL success = data && [data writeToFile:path atomically:YES];
        dispatch_async(dispatch_get_main_queue(), ^{
            [self send:success ? [@"ok:" stringByAppendingString:path] : @"error:Could not read the selected photo."];
        });
    }];
}
@end

extern "C" void PTWPickPhoto(const char* receiver) {
    NSString* target = [NSString stringWithUTF8String:receiver];
    dispatch_async(dispatch_get_main_queue(), ^{
        if (@available(iOS 14, *)) {
            activePicker = [PTWPhotoDelegate new];
            activePicker.receiver = target;
            PHPickerConfiguration* config = [[PHPickerConfiguration alloc] init];
            config.filter = PHPickerFilter.imagesFilter;
            config.selectionLimit = 1;
            PHPickerViewController* picker = [[PHPickerViewController alloc] initWithConfiguration:config];
            picker.delegate = activePicker;
            [UnityGetGLViewController() presentViewController:picker animated:YES completion:nil];
        } else {
            UnitySendMessage(target.UTF8String, "OnPhotoPicked", "error:Photo selection requires iOS 14 or later.");
        }
    });
}

static void PTWPresentCamera(NSString* receiver) {
    UIViewController* presenter = UnityGetGLViewController();
    if (!presenter || presenter.presentedViewController) {
        UnitySendMessage(receiver.UTF8String, "OnPhotoPicked", "error:Close the current dialog before opening the camera.");
        return;
    }
    if (![UIImagePickerController isSourceTypeAvailable:UIImagePickerControllerSourceTypeCamera]) {
        UnitySendMessage(receiver.UTF8String, "OnPhotoPicked", "error:No camera is available. Choose a photo from the gallery.");
        return;
    }
    activePicker = [PTWPhotoDelegate new];
    activePicker.receiver = receiver;
    UIImagePickerController* camera = [UIImagePickerController new];
    camera.sourceType = UIImagePickerControllerSourceTypeCamera;
    camera.mediaTypes = @[@"public.image"];
    camera.cameraCaptureMode = UIImagePickerControllerCameraCaptureModePhoto;
    camera.allowsEditing = NO;
    camera.showsCameraControls = YES;
    camera.modalPresentationStyle = UIModalPresentationFullScreen;
    camera.delegate = activePicker;
    [presenter presentViewController:camera animated:YES completion:nil];
}

extern "C" void PTWTakePhoto(const char* receiver) {
    NSString* target = [NSString stringWithUTF8String:receiver];
    dispatch_async(dispatch_get_main_queue(), ^{
        AVAuthorizationStatus status = [AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
        if (status == AVAuthorizationStatusAuthorized) {
            PTWPresentCamera(target);
        } else if (status == AVAuthorizationStatusNotDetermined) {
            [AVCaptureDevice requestAccessForMediaType:AVMediaTypeVideo completionHandler:^(BOOL granted) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    if (granted) PTWPresentCamera(target);
                    else UnitySendMessage(target.UTF8String, "OnPhotoPicked", "error:Camera permission denied. Enable Camera in Settings or choose a photo from the gallery.");
                });
            }];
        } else {
            UnitySendMessage(target.UTF8String, "OnPhotoPicked", "error:Camera access is disabled. Enable Camera in Settings or choose a photo from the gallery.");
        }
    });
}
