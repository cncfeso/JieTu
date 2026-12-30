import java.awt.image.BufferedImage;
import java.io.*;
import java.nio.file.Files;
import java.util.*;
import javax.imageio.ImageIO;
import com.uiloalxise.*;
// The upstream library must be present on the compiler classpath.
public class JavaUtilsFixture {
    public static void main(String[] args)throws Exception{
      var image=ImageIO.read(new File(args[0]));
      int w=image.getWidth(),h=image.getHeight();
      new File(args[1]).mkdirs();
      for(int i=1;i<=6;i++){
          ImageData q=new ImageData(image.getRGB(0,0,w,h,null,0,w),w,h);
          var out=switch(i){
             case 1->Util.tomatoEncrypt("1",q);
             case 2->Util.blockEncrypt("0.666",q);
             case 3->Util.rowPixelEncrypt("0.666",q);
             case 4->Util.perPixelEncrypt("0.666",q);
             case 5->Util.picEncryptRowEncrypt("0.666",q);
             default->Util.picEncryptRowColumnEncrypt("0.666",q);
          };
          var dst=new BufferedImage(out.getWidth(),out.getHeight(),BufferedImage.TYPE_INT_ARGB);
          dst.setRGB(0,0,out.getWidth(),out.getHeight(),out.getPixels(),0,out.getWidth());
          ImageIO.write(dst,"png",new File(args[1],"utils-"+i+".png"));
      }
    }
}
