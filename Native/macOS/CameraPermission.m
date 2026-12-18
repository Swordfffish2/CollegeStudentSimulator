// Permission only. This bridge never creates a capture session or accesses a frame.
// Build from the project root with the command in build-camera-permission.sh.
#import <AVFoundation/AVFoundation.h>

int CSSCameraAuthorization(void)
{
    return (int)[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeVideo];
}

void CSSRequestCameraAuthorization(void)
{
    if (CSSCameraAuthorization() == AVAuthorizationStatusNotDetermined)
        [AVCaptureDevice requestAccessForMediaType:AVMediaTypeVideo completionHandler:^(BOOL granted) {}];
}
